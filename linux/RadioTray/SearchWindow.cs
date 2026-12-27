using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>"Cerca stazioni": Radio Browser, i canali di SomaFM o l'elenco Icecast di Xiph. Doppio clic per ascoltare.</summary>
    internal sealed class SearchWindow : Window
    {
        private static readonly int[] Qualities = { 0, 64, 128, 192 };
        private static readonly string[] Hints =
        {
            "Scrivi il nome di una radio (per esempio \"Radio Italia\") o un genere (jazz, rock, news…) e premi Invio.",
            "I canali di SomaFM, la radio indipendente di San Francisco senza pubblicità.",
            "L'elenco pubblico dei server Icecast: tante radio piccole o amatoriali. La prima ricerca del giorno scarica circa 9 MB.",
        };
        private readonly Settings _settings;
        private readonly ComboBox _source = new ComboBox { Width = 145, ItemsSource = new[] { "Radio Browser", "SomaFM", "Xiph (Icecast)" }, SelectedIndex = 0 };
        private readonly TextBox _query = new TextBox { Width = 220, Watermark = "Nome o genere" };
        private readonly ComboBox _mode = new ComboBox { Width = 140, ItemsSource = new[] { "per nome", "per genere", "le più ascoltate" }, SelectedIndex = 0 };
        private readonly ComboBox _country = new ComboBox { Width = 160, ItemsSource = new[] { "in Italia", "in tutto il mondo" }, SelectedIndex = 0 };
        private readonly ComboBox _quality = new ComboBox { Width = 165, ItemsSource = new[] { "qualità: tutte", "almeno 64 kbps", "almeno 128 kbps", "almeno 192 kbps" } };
        private readonly ListBox _list = new ListBox();
        private readonly TextBlock _status = Ui.Text(Hints[0], true);
        private readonly Button _go, _listen, _add;
        private List<FoundStation> _found;
        private string _note = "";
        private CancellationTokenSource _cts;

        public SearchWindow(WindowIcon icon, Settings settings, Action<string, string> listen, Action<Window, FoundStation> add)
        {
            _settings = settings;
            Title = "Cerca stazioni - RadioTray";
            Icon = icon;
            Width = 960; Height = 580; MinWidth = 960; MinHeight = 340;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FoundStation Chosen() => _list.SelectedItem as FoundStation;
            void Listen() { if (Chosen() is FoundStation s) listen(s.Name, s.Url); }
            _go = Ui.Button("Cerca", Search, true);
            _listen = Ui.Button("▶ Ascolta", Listen);
            _add = Ui.Button("Aggiungi alle stazioni…", () => { if (Chosen() is FoundStation s) add(this, s); });

            _quality.SelectedIndex = Math.Max(0, Array.IndexOf(Qualities, settings.SearchMinBitrate));
            _quality.SelectionChanged += (s, e) => { settings.SearchMinBitrate = Qualities[_quality.SelectedIndex]; settings.Save(); if (_found != null) ShowResults(); };
            _mode.SelectionChanged += (s, e) => _query.IsEnabled = _mode.SelectedIndex != 2;
            _source.SelectionChanged += (s, e) =>
            {
                _country.IsEnabled = _source.SelectedIndex == 0;   // gli altri due elenchi non dicono il paese
                _status.Text = Hints[_source.SelectedIndex];
                if (_source.SelectedIndex == 1) Search();
            };
            _query.KeyDown += (s, e) => { if (e.Key == Key.Enter) Search(); };
            Ui.LogClosing(this);   // niente Esc per chiudere: la finestra si è chiusa da sola a un utente
            _list.ItemTemplate = new FuncDataTemplate<FoundStation>((f, _) => Line(f), true);
            _list.SelectionChanged += (s, e) => _listen.IsEnabled = _add.IsEnabled = Chosen() != null;
            _list.DoubleTapped += (s, e) => Listen();
            _listen.IsEnabled = _add.IsEnabled = false;

            var top = Ui.Row(_source, _query, _mode, _country, _quality, _go);
            var buttons = Ui.Row(_listen, _add, Ui.Button("Chiudi", () => { Log.Write("Ricerca: premuto Chiudi"); Close(); }));
            Content = Ui.Framed(top, _list, _status, buttons);
            Opened += (s, e) => _query.Focus();
            Closed += (s, e) => _cts?.Cancel();
        }

        private static Control Line(FoundStation f)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,110,50,3*"), ColumnSpacing = 12 };
            if (f == null) return g;
            string[] cells = { f.Name, f.FormatDescription, f.Country, f.Tags };
            for (int i = 0; i < cells.Length; i++)
            {
                var b = new TextBlock { Text = cells[i], TextTrimming = TextTrimming.CharacterEllipsis, Opacity = i == 0 ? 1 : 0.7 };
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
            if (!string.IsNullOrEmpty(f.Description)) ToolTip.SetTip(g, f.Description);
            return g;
        }

        private async void Search()
        {
            var mode = (RadioBrowser.Mode)_mode.SelectedIndex;
            string text = (_query.Text ?? "").Trim();
            int source = _source.SelectedIndex;
            if (mode == RadioBrowser.Mode.Top) text = "";
            else if (text.Length == 0 && source == 0) { _query.Focus(); return; }
            string country = _country.SelectedIndex == 0 ? "IT" : null;
            bool genre = mode == RadioBrowser.Mode.Tag;
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            _go.IsEnabled = false;
            _found = null;
            _list.ItemsSource = null;
            _status.Text = "Ricerca in corso…";
            try
            {
                var (found, note) = await Task.Run(() => source == 1 ? StationSearch.SomaFmAsync(text, genre, cts.Token) : source == 2 ? StationSearch.XiphAsync(text, genre, cts.Token)
                                                       : StationSearch.RadioBrowserAsync(mode, text, country, cts.Token));
                if (cts.IsCancellationRequested) return;
                if (found == null) { _status.Text = "L'archivio delle stazioni non risponde. Riprova tra poco."; return; }
                _found = found;
                _note = note;
                ShowResults();
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is NetException || e is IOException) { if (!cts.IsCancellationRequested) _status.Text = "Ricerca non riuscita: " + e.Message; }
            finally { if (_cts == cts) _go.IsEnabled = true; }
        }

        private void ShowResults()
        {
            int min = Qualities[Math.Max(0, _quality.SelectedIndex)];
            var shown = RadioBrowser.WithMinimumBitrate(_found, min).ToList();
            _list.ItemsSource = shown;
            if (shown.Count > 0) _list.SelectedIndex = 0;
            int hidden = _found.Count - shown.Count;
            _status.Text = _found.Count == 0 ? "Nessuna stazione trovata." : (shown.Count == 1 ? "1 stazione" : $"{shown.Count} stazioni") + _note
                           + (hidden > 0 ? $", {hidden} nascoste perché sotto i {min} kbps" : "") + ". Doppio clic per ascoltare.";
        }
    }
}
