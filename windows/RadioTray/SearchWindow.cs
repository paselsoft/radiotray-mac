using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>"Cerca stazioni": l'archivio pubblico Radio Browser, i canali di SomaFM o l'elenco Icecast di Xiph, attraverso il proxy.</summary>
    internal sealed class SearchWindow : Form
    {
        private readonly Action<string, string> _listen;     // nome, indirizzo
        private readonly Action<FoundStation> _add;
        private readonly Settings _settings;
        private static readonly int[] Qualities = { 0, 64, 128, 192 };
        private readonly ComboBox _quality = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
        private List<FoundStation> _found;                   // risultati prima del filtro della qualità
        private string _note = "";
        private readonly TextBox _query = new TextBox { Width = 240 };
        private readonly ComboBox _source = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        private static List<FoundStation> _somaFm;           // canali di SomaFM, letti una volta per sessione
        private static List<FoundStation> _xiph;             // elenco di Xiph in memoria
        private static DateTime _xiphLoaded;
        private readonly ComboBox _mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        private readonly ComboBox _country = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        private readonly Button _go = new Button { Text = "Cerca", AutoSize = true };
        private readonly ListView _list = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill, MultiSelect = false };
        private readonly Label _status = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) };
        private CancellationTokenSource _cts;

        public SearchWindow(Action<string, string> listen, Action<FoundStation> add, Settings settings)
        {
            _listen = listen;
            _add = add;
            _settings = settings;
            Text = "Cerca stazioni - RadioTray";
            Icon = Icons.App;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Font;
            Font = SystemFonts.MessageBoxFont;
            Size = new Size(1000, 560);
            MinimumSize = new Size(600, 320);

            _mode.Items.AddRange(new object[] { "per nome", "per genere", "più ascoltate" });
            _mode.SelectedIndex = 0;
            _country.Items.AddRange(new object[] { "in Italia", "in tutto il mondo" });
            _country.SelectedIndex = 0;
            _mode.SelectedIndexChanged += (s, e) => _query.Enabled = _mode.SelectedIndex != 2;
            _source.Items.AddRange(new object[] { "Radio Browser", "SomaFM", "Xiph (Icecast)" });
            _source.SelectedIndex = 0;
            _source.SelectedIndexChanged += (s, e) =>
            {
                _country.Enabled = _source.SelectedIndex == 0;   // SomaFM e Xiph non dicono il paese
                _mode.Items[2] = _source.SelectedIndex == 0 ? "più ascoltate" : "tutte";
                _status.Text = _source.SelectedIndex == 1 ? "I canali di SomaFM, la radio indipendente di San Francisco senza pubblicità: premi Cerca per vederli tutti."
                             : _source.SelectedIndex == 2 ? "L'elenco pubblico dei server Icecast (Xiph): tante radio piccole o amatoriali, alcune rispondono solo a tratti."
                             : "Scrivi il nome di una radio (per esempio \"Radio Italia\") o un genere (jazz, rock, news…). Doppio clic per ascoltare.";
                if (_source.SelectedIndex == 1) Search();
            };
            _quality.Items.AddRange(new object[] { "qualità: tutte", "almeno 64 kbps", "almeno 128 kbps", "almeno 192 kbps" });
            _quality.SelectedIndex = Math.Max(0, Array.IndexOf(Qualities, _settings.SearchMinBitrate));
            _quality.SelectedIndexChanged += (s, e) =>
            {
                _settings.SearchMinBitrate = Qualities[_quality.SelectedIndex];
                _settings.Save();
                if (_found != null) ShowResults();
            };

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 8, 8, 0), WrapContents = false };
            top.Controls.AddRange(new Control[] { _source, _query, _mode, _country, _quality, _go });
            _go.Click += (s, e) => Search();
            AcceptButton = _go;

            _list.Columns.Add("Nome", 300);
            _list.Columns.Add("Formato", 110);
            _list.Columns.Add("Paese", 60);
            _list.Columns.Add("Genere", 330);
            _list.DoubleClick += (s, e) => Listen();
            _list.ShowItemToolTips = true;

            var bottom = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 44, ColumnCount = 2, Padding = new Padding(8, 6, 8, 6) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Right };
            var listenButton = new Button { Text = "Ascolta", AutoSize = true };
            listenButton.Click += (s, e) => Listen();
            var addButton = new Button { Text = "Aggiungi alle stazioni…", AutoSize = true };
            addButton.Click += (s, e) => Add();
            var close = new Button { Text = "Chiudi", AutoSize = true };
            close.Click += (s, e) => Close();
            buttons.Controls.AddRange(new Control[] { listenButton, addButton, close });
            bottom.Controls.Add(_status, 0, 0);
            bottom.Controls.Add(buttons, 1, 0);
            CancelButton = close;

            Controls.Add(_list);
            Controls.Add(top);
            Controls.Add(bottom);
            _status.Text = "Scrivi il nome di una radio (per esempio \"Radio Italia\") o un genere (jazz, rock, news…). Doppio clic per ascoltare.";
            Shown += (s, e) => _query.Focus();
            FormClosed += (s, e) => _cts?.Cancel();
        }

        private FoundStation SelectedStation => _list.SelectedItems.Count > 0 ? (FoundStation)_list.SelectedItems[0].Tag : null;

        private void Listen()
        {
            var s = SelectedStation;
            if (s == null) return;
            if (!s.Playable && MessageBox.Show(this, $"Il formato {s.Codec} non si può ancora ascoltare su Windows. Provare lo stesso?", Text,
                                               MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _listen(s.Name, s.Url);
        }

        private void Add()
        {
            var s = SelectedStation;
            if (s != null) _add(s);
        }

        private async void Search()
        {
            var mode = (RadioBrowser.Mode)_mode.SelectedIndex;
            string text = _query.Text.Trim();
            int source = _source.SelectedIndex;
            if (source == 0 && mode != RadioBrowser.Mode.Top && text.Length == 0) { _query.Focus(); return; }
            if (source != 0)
            {
                await SearchDirectory(source, mode == RadioBrowser.Mode.Top ? "" : text, mode == RadioBrowser.Mode.Tag);
                return;
            }
            string country = _country.SelectedIndex == 0 ? "IT" : null;
            _cts?.Cancel();
            var cts = new CancellationTokenSource();
            _cts = cts;
            _go.Enabled = false;
            _status.Text = "Ricerca in corso…";
            _list.Items.Clear();
            _found = null;
            try
            {
                var found = await Task.Run(() => Query(mode, text, country, cts.Token));
                string note = "";
                if (found != null && found.Count == 0 && mode == RadioBrowser.Mode.Name)
                {
                    // niente col nome scritto: sigle e nomi corti (RMC, RDS, Subasio…)
                    foreach (var alt in RadioBrowser.AlternativeNames(text))
                    {
                        if (cts.IsCancellationRequested) return;
                        _status.Text = $"Nessun risultato per \"{text}\", provo \"{alt}\"…";
                        found = await Task.Run(() => Query(mode, alt, country, cts.Token));
                        if (found == null || found.Count > 0) { note = $" (cercato come \"{alt}\")"; break; }
                    }
                }
                if (cts.IsCancellationRequested) return;
                if (found == null)
                {
                    _status.Text = "L'archivio delle stazioni non risponde. Riprova tra poco.";
                    return;
                }
                _found = found;
                _note = note;
                ShowResults();
            }
            finally
            {
                if (_cts == cts) _go.Enabled = true;
            }
        }

        /// <summary>SomaFM (1) o Xiph (2): l'elenco si scarica (Xiph al massimo una volta al giorno) e si cerca qui.</summary>
        private async Task SearchDirectory(int source, string text, bool byGenre)
        {
            _cts?.Cancel();
            var cts = new CancellationTokenSource();
            _cts = cts;
            _go.Enabled = false;
            _list.Items.Clear();
            _found = null;
            try
            {
                List<FoundStation> all;
                if (source == 1)
                {
                    _status.Text = "Leggo i canali di SomaFM…";
                    all = _somaFm ?? (_somaFm = await Task.Run(() => StationDirectories.SomaFmFromJson(Download(StationDirectories.SomaFmUrl, 30, cts.Token))));
                }
                else
                {
                    if (_xiph == null || DateTime.Now - _xiphLoaded > StationDirectories.XiphMaxAge)
                    {
                        _status.Text = "Leggo l'elenco di Xiph (la prima volta del giorno si scaricano circa 9 MB)…";
                        _xiph = await Task.Run(() => LoadXiph(cts.Token));
                        _xiphLoaded = DateTime.Now;
                    }
                    all = _xiph;
                }
                if (cts.IsCancellationRequested) return;
                if (all == null)
                {
                    _status.Text = (source == 1 ? "SomaFM" : "Xiph") + " non risponde. Riprova tra poco.";
                    return;
                }
                _found = StationDirectories.Search(all, text, byGenre, source == 2 ? StationDirectories.XiphMaxResults : int.MaxValue);
                _note = source == 2 && _found.Count == StationDirectories.XiphMaxResults ? $" (le prime {StationDirectories.XiphMaxResults}: scrivi qualcosa di più preciso)" : "";
                ShowResults();
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                Log.Write("Ricerca nell'elenco non riuscita: " + e.Message);
                if (!cts.IsCancellationRequested) _status.Text = "Ricerca non riuscita: " + e.Message;
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (_cts == cts) _go.Enabled = true;
            }
        }

        private static string Download(string url, int seconds, CancellationToken ct)
        {
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timer.CancelAfter(TimeSpan.FromSeconds(seconds));
                using (var r = Net.GetHeadersAsync(new Uri(url), false, TimeSpan.FromSeconds(20), timer.Token).GetAwaiter().GetResult())
                {
                    if (!r.IsSuccessStatusCode) throw new NetException($"HTTP {(int)r.StatusCode}");
                    try { return r.Content.ReadAsStringAsync().GetAwaiter().GetResult(); }
                    catch (Exception) when (timer.IsCancellationRequested && !ct.IsCancellationRequested) { throw new NetException("scaricamento troppo lento"); }
                }
            }
        }

        /// <summary>L'elenco di Xiph: dal file salvato se ha meno di un giorno, se no scaricato di nuovo (e salvato).</summary>
        private static List<FoundStation> LoadXiph(CancellationToken ct)
        {
            string path = System.IO.Path.Combine(AppPaths.Folder, "xiph-stazioni.xml");
            var info = new System.IO.FileInfo(path);
            if (!info.Exists || DateTime.Now - info.LastWriteTime > StationDirectories.XiphMaxAge)
            {
                try
                {
                    string xml = Download(StationDirectories.XiphUrl, 180, ct);
                    var list = StationDirectories.XiphFromXml(xml);
                    if (list != null && list.Count > 0)
                    {
                        Ui.WriteText(path, xml);
                        Log.Write($"Elenco di Xiph scaricato: {list.Count} stazioni");
                        return list;
                    }
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    Log.Write("Elenco di Xiph non scaricato: " + e.Message);
                    if (!info.Exists) return null;   // si usa la copia vecchia, se c'è
                }
            }
            return StationDirectories.XiphFromXml(System.IO.File.ReadAllText(path));
        }

        /// <summary>Mostra i risultati che passano il filtro della qualità.</summary>
        private void ShowResults()
        {
            int min = Qualities[Math.Max(0, _quality.SelectedIndex)];
            var shown = RadioBrowser.WithMinimumBitrate(_found, min);
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var s in shown)
            {
                var item = new ListViewItem(new[] { s.Name, s.FormatDescription, s.Country, s.Tags }) { Tag = s, ToolTipText = s.Description };
                if (!s.Playable) { item.ForeColor = SystemColors.GrayText; item.ToolTipText = "Formato non ancora supportato su Windows"; }
                _list.Items.Add(item);
            }
            _list.EndUpdate();
            if (_list.Items.Count > 0) _list.Items[0].Selected = true;
            int bad = shown.Count(s => !s.Playable);
            int hidden = _found.Count - shown.Count;
            string filter = hidden > 0 ? $", {hidden} nascoste perché sotto i {min} kbps" : "";
            _status.Text = _found.Count == 0 ? "Nessuna stazione trovata." :
                $"{shown.Count} stazioni{_note}{filter}" + (bad > 0 ? $", in grigio {bad} in formati non ancora supportati" : "") + ". Doppio clic per ascoltare.";
        }

        /// <summary>La ricerca su un server dell'archivio, poi sugli altri se non risponde. Null se nessuno risponde.</summary>
        private static List<FoundStation> Query(RadioBrowser.Mode mode, string text, string country, CancellationToken ct)
        {
            foreach (var server in RadioBrowser.Servers)
            {
                if (ct.IsCancellationRequested) return null;
                try
                {
                    var uri = new Uri(RadioBrowser.SearchUrl(server, mode, text, country));
                    using (var r = Net.GetHeadersAsync(uri, false, TimeSpan.FromSeconds(12), ct).GetAwaiter().GetResult())
                    {
                        if (!r.IsSuccessStatusCode) { Log.Write($"Radio Browser {server}: HTTP {(int)r.StatusCode}"); continue; }
                        var list = RadioBrowser.StationsFromJson(r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                        if (list != null) return list;
                    }
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    Log.Write($"Radio Browser {server} non disponibile: {e.Message}");
                }
                catch (OperationCanceledException) { return null; }
            }
            return null;
        }
    }
}
