using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace RadioTray
{
    /// <summary>Brani preferiti: ricerca, filtro per stazione, ordine, ricerca sul web, copia, CSV.</summary>
    internal sealed class FavoritesWindow : Window
    {
        private const string AllStations = "Tutte le stazioni";
        private readonly Func<FavoriteTracks> _tracks;
        private readonly Action<IEnumerable<FavoriteTrack>> _remove;
        private readonly TextBox _search = new TextBox { Watermark = "Cerca titolo o artista", Width = 230 };
        private readonly ComboBox _station = new ComboBox { Width = 210 };
        private readonly ComboBox _order = new ComboBox { Width = 170, ItemsSource = new[] { "Più recenti", "Titolo", "Artista", "Stazione" }, SelectedIndex = 0 };
        private readonly ListBox _list = new ListBox { SelectionMode = SelectionMode.Multiple };
        private readonly TextBlock _status = Ui.Text("", true);
        private readonly List<Button> _forSelection = new List<Button>();
        private bool _filling, _confirm;

        public FavoritesWindow(WindowIcon icon, Func<FavoriteTracks> tracks, Action<IEnumerable<FavoriteTrack>> remove)
        {
            _tracks = tracks;
            _remove = remove;
            Title = "Brani preferiti - RadioTray";
            Icon = icon;
            Width = 860; Height = 560; MinWidth = 700; MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _list.ItemTemplate = new FuncDataTemplate<FavoriteTrack>((t, _) => Line(t), true);
            _list.DoubleTapped += (s, e) => SearchWeb(TrackSearchSite.YouTube);
            _list.SelectionChanged += (s, e) => { _confirm = false; UpdateButtons(); };
            _search.TextChanged += (s, e) => Fill();
            _station.SelectionChanged += (s, e) => Fill();
            _order.SelectionChanged += (s, e) => Fill();

            var menu = new ContextMenu();
            void Add(string text, Action action) { var i = new MenuItem { Header = text }; i.Click += (s, e) => action(); menu.Items.Add(i); }
            Add("Cerca su YouTube", () => SearchWeb(TrackSearchSite.YouTube));
            Add("Cerca su YouTube Music", () => SearchWeb(TrackSearchSite.YouTubeMusic));
            Add("Cerca su Spotify", () => SearchWeb(TrackSearchSite.Spotify));
            Add("Cerca su Apple Music", () => SearchWeb(TrackSearchSite.AppleMusic));
            menu.Items.Add(new Separator());
            Add("Copia", Copy);
            _list.ContextMenu = menu;

            var top = Ui.Row(_search, _station, _order);
            top.Margin = new Thickness(12);
            Button Sel(Button b) { _forSelection.Add(b); return b; }
            var buttons = Ui.Row(Sel(Ui.Button("Cerca su YouTube", () => SearchWeb(TrackSearchSite.YouTube))), Sel(Ui.Button("Copia", Copy)), Sel(Ui.Button("Elimina", Delete)),
                                 Ui.Button("Esporta CSV…", Export), Ui.Button("Chiudi", Close));
            var bottom = new DockPanel { Margin = new Thickness(12) };
            DockPanel.SetDock(buttons, Dock.Right);
            bottom.Children.Add(buttons);
            bottom.Children.Add(_status);
            var all = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            all.Children.Add(top);
            all.Children.Add(bottom);
            all.Children.Add(_list);
            Content = all;

            KeyDown += (s, e) =>
            {
                bool typing = _search.IsFocused;
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Delete && !typing) Delete();
                else if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control && !typing) Copy();
                else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) _search.Focus();
                else return;
                e.Handled = true;
            };
            Refill();
        }

        private static Control Line(FavoriteTrack t)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,2*,2*,130"), ColumnSpacing = 12 };
            void Cell(int column, string text, bool soft)
            {
                var b = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = soft ? 0.7 : 1 };
                Grid.SetColumn(b, column);
                g.Children.Add(b);
            }
            if (t == null) return g;
            Cell(0, t.Title, false);
            Cell(1, t.Artist, false);
            Cell(2, t.Station, true);
            Cell(3, t.Added.Year > 1970 ? t.Added.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "", true);
            return g;
        }

        /// <summary>Da chiamare quando i preferiti cambiano mentre la finestra è aperta.</summary>
        public void Refill()
        {
            _filling = true;
            string selected = _station.SelectedItem as string;
            var stations = new[] { AllStations }.Concat(_tracks().Stations()).ToList();
            _station.ItemsSource = stations;
            _station.SelectedItem = selected != null && stations.Contains(selected) ? selected : AllStations;
            _filling = false;
            Fill();
        }

        private void Fill()
        {
            if (_filling) return;
            string station = _station.SelectedItem as string;
            IEnumerable<FavoriteTrack> tracks = _tracks().Matching(_search.Text ?? "", station == AllStations ? null : station);
            var ignoreCase = StringComparer.CurrentCultureIgnoreCase;
            switch (_order.SelectedIndex)
            {
                case 1: tracks = tracks.OrderBy(t => t.Title, ignoreCase); break;
                case 2: tracks = tracks.OrderBy(t => t.Artist, ignoreCase).ThenBy(t => t.Title, ignoreCase); break;
                case 3: tracks = tracks.OrderBy(t => t.Station, ignoreCase).ThenByDescending(t => t.Added); break;
                default: tracks = tracks.OrderByDescending(t => t.Added); break;
            }
            var list = tracks.ToList();
            _list.ItemsSource = list;
            int total = _tracks().Tracks.Count;
            _status.Text = total == 0 ? "Ancora nessun brano: premi ★ nella notifica o Ctrl+Alt+B" : list.Count == total ? $"{total} brani" : $"{list.Count} di {total} brani";
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool any = _list.SelectedItems.Count > 0;
            foreach (var b in _forSelection) b.IsEnabled = any;
            _forSelection[2].Content = _confirm ? $"Elimino {_list.SelectedItems.Count} brani?" : "Elimina";
        }

        private List<FavoriteTrack> Selected() => _list.SelectedItems.OfType<FavoriteTrack>().ToList();

        private void SearchWeb(TrackSearchSite site)
        {
            var t = Selected().FirstOrDefault();
            if (t != null) Ui.Open(FavoriteTracks.SearchUrl(t, site));
        }

        private async void Copy()
        {
            var sel = Selected();
            if (sel.Count > 0 && Clipboard != null) await Clipboard.SetTextAsync(string.Join("\n", sel.Select(t => t.DisplayText)));
        }

        /// <summary>Più brani insieme si eliminano al secondo clic.</summary>
        private void Delete()
        {
            var sel = Selected();
            if (sel.Count == 0) return;
            if (sel.Count > 1 && !_confirm) { _confirm = true; UpdateButtons(); return; }
            _confirm = false;
            _remove(sel);
            Refill();
        }

        private async void Export()
        {
            var tracks = _list.ItemsSource.Cast<FavoriteTrack>().ToList();
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Esporta i brani preferiti", SuggestedFileName = "Brani preferiti.csv", DefaultExtension = "csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV") { Patterns = new[] { "*.csv" } } },
            });
            if (file == null) return;
            try
            {
                using (var s = await file.OpenWriteAsync())
                using (var w = new StreamWriter(s, new UTF8Encoding(false))) await w.WriteAsync(FavoriteTracks.Csv(tracks));
                _status.Text = "Esportato: " + file.Name;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _status.Text = "Impossibile salvare: " + e.Message; }
        }
    }
}
