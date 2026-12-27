using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace RadioTray
{
    /// <summary>L'app: icona nell'area di notifica, menu, stazioni, titoli. Come TrayApp della versione per Windows, senza finestre.</summary>
    internal sealed class TrayApp : Application
    {
        public static readonly string[] Commands = { "play-pause", "play", "stop", "next", "previous", "volume-up", "volume-down", "favorite", "status", "quit" };
        private const int HistoryLimit = 50, MenuLineLength = 55;

        private static TrayApp _app;
        private SynchronizationContext _ui;
        private Settings _settings;
        private Player _player;
        private OnAirPoller _onAir;
        private Desktop _desktop;
        private HotKeys _hotKeys;
        private TrayIcon _icon;
        private readonly NativeMenu _menu = new NativeMenu();
        private string _menuSignature;
        private bool _refreshPending;
        private WindowIcon _on, _off;
        private PosixSignalRegistration _term, _int;

        private Bookmarks _bookmarks = new Bookmarks();
        private FileSystemWatcher _watcher;
        private DispatcherTimer _reload;
        private FavoriteTracks _favorites = new FavoriteTracks(), _history = new FavoriteTracks();
        private List<Shows.Radio> _schedules = new List<Shows.Radio>();

        private string _group;
        private Station _station;
        private TrackInfo _track = TrackInfo.Create(null, null);
        private string _cover;
        private string _serviceProgram;   // programma dal servizio della radio (Rai, Radio Italia)
        private Show _show;

        public override void OnFrameworkInitializationCompleted()
        {
            _app = this;
            _ui = SynchronizationContext.Current;
            _settings = Settings.Load();
            _on = LoadIcon("accesa.png");
            _off = LoadIcon("spenta.png");
            _favorites = LoadTracks(AppPaths.Favorites);
            _history = LoadTracks(AppPaths.History);
            _schedules = Shows.ParseBuiltIn(Resource("palinsesti.json"));

            _desktop = new Desktop(_ui, c => Run(c), v => SetVolume(v, false));
            _player = new Player(_ui) { Volume = _settings.Volume };
            _player.StateChanged += OnState;
            _player.TitleReceived += OnTitle;
            _player.SongReceived += (title, artist, cover) => OnSong(title, artist, cover, false);
            _player.Failed += m => _desktop.Notify(_station?.Name ?? "RadioTray", m);
            _player.Notice += m => _desktop.Notify(_station?.Name ?? "RadioTray", m);
            _onAir = new OnAirPoller(_ui);
            _onAir.Song += (title, artist, cover) => OnSong(title, artist, cover, true);
            _onAir.Program += OnProgram;

            LoadBookmarks(false);
            RestoreStation();
            Watch();

            _icon = new TrayIcon { Icon = _off, ToolTipText = "RadioTray (spenta)", Menu = _menu, IsVisible = true };
            _icon.Clicked += (s, e) => Run("play-pause");
            BuildMenu();
            TrayIcon.SetIcons(this, new TrayIcons { _icon });

            var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            clock.Tick += (s, e) => { UpdateShow(); Refresh(); };
            clock.Start();
            _term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; _ui.Post(_ => Quit(), null); });
            _int = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; _ui.Post(_ => Quit(), null); });
            ConnectDesktop();
            if (_settings.HotKeys) StartHotKeys();
            if (_settings.PlayOnStart) Play();
            base.OnFrameworkInitializationCompleted();
        }

        private async void ConnectDesktop()
        {
            await Task.Run(_desktop.ConnectAsync);
            Refresh();
        }

        private static Stream ResourceStream(string name) => typeof(TrayApp).Assembly.GetManifestResourceStream(name);
        private static string Resource(string name) { using (var r = new StreamReader(ResourceStream(name), Encoding.UTF8)) return r.ReadToEnd(); }
        private static WindowIcon LoadIcon(string name) { using (var s = ResourceStream(name)) return new WindowIcon(new Bitmap(s)); }

        private static FavoriteTracks LoadTracks(string path)
        {
            var t = FavoriteTracks.FromFile(path, out string error);
            if (error != null) Log.Write(Path.GetFileName(path) + " non leggibile: " + error);
            return t ?? new FavoriteTracks();
        }

        private static void SaveTracks(string path, FavoriteTracks tracks)
        {
            try
            {
                File.WriteAllText(path + ".tmp", tracks.ToJson(), new UTF8Encoding(false));
                File.Move(path + ".tmp", path, true);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Impossibile salvare " + path + ": " + e.Message); }
        }

        #region Comandi

        /// <summary>Un comando da riga di comando, eseguito sul thread dell'interfaccia; restituisce la risposta da stampare.</summary>
        public static async Task<string> RunCommand(string command)
        {
            for (int i = 0; i < 40 && _app?._icon == null; i++) await Task.Delay(50);   // l'app si sta avviando
            return _app == null ? "RadioTray si sta avviando" : await Dispatcher.UIThread.InvokeAsync(() => _app.Run(command));
        }

        private string Run(string command)
        {
            switch (command)
            {
                case "play-pause": if (_player.State == PlayerState.Stopped) Play(); else Stop(); break;
                case "play": if (_player.State == PlayerState.Stopped) Play(); break;
                case "stop": Stop(); break;
                case "next": Step(+1); break;
                case "previous": Step(-1); break;
                case "volume-up": SetVolume(_player.Volume + 5, true); break;
                case "volume-down": SetVolume(_player.Volume - 5, true); break;
                case "favorite": AddCurrentFavorite(); break;
                case "quit": _ui.Post(_ => Quit(), null); return "RadioTray si chiude";
                case "hello": _desktop.Notify("RadioTray è già aperto", "L'icona è nell'area di notifica del pannello"); return "RadioTray è già in esecuzione";
            }
            return Status();
        }

        private string Status()
        {
            string state = _player.State == PlayerState.Playing ? "in onda" : _player.State == PlayerState.Connecting ? "connessione" : "spenta";
            var lines = new List<string> { $"{_station?.Name ?? "nessuna stazione"}: {state}, volume {_player.Volume}%" };
            if (_player.Format != null) lines.Add(_player.Format);
            if (!_track.IsEmpty) lines.Add("♪ " + OneLine(_track));
            else if (_show != null) lines.Add(_show.Name);
            return string.Join("\n", lines);
        }

        private void Quit()
        {
            Log.Write("Chiusura");
            _hotKeys?.Dispose();
            _onAir.Dispose();
            _player.Dispose();
            _settings.Save();
            _icon.IsVisible = false;
            _desktop.Dispose();
            (ApplicationLifetime as IControlledApplicationLifetime)?.Shutdown();
        }

        private void StartHotKeys()
        {
            _hotKeys = HotKeys.Start(_ui, c => Run(c));
            if (_hotKeys == null) Log.Write("Scorciatoie da tastiera non disponibili (serve una sessione X11)");
            else if (_hotKeys.Failed.Count > 0) Log.Write("Scorciatoie già usate da altri programmi: " + string.Join("; ", _hotKeys.Failed));
        }

        #endregion

        #region Stazioni

        private void LoadBookmarks(bool announce)
        {
            if (!File.Exists(AppPaths.Bookmarks))
            {
                File.WriteAllText(AppPaths.Bookmarks, Resource("bookmarks.json"), new UTF8Encoding(false));
                Log.Write("Creato " + AppPaths.Bookmarks + " con le stazioni predefinite");
            }
            var b = Bookmarks.FromFile(AppPaths.Bookmarks, out string error);
            if (b == null)
            {
                Log.Write("Stazioni non caricate: " + error);
                _desktop.Notify("Errore nel file delle stazioni", error);
                return;
            }
            _bookmarks = b;
            Log.Write($"Caricate {b.StationCount} stazioni in {b.Groups.Count} gruppi");
            if (announce) _desktop.Notify("Stazioni ricaricate", $"{b.StationCount} stazioni");
            if (_station != null) _station = _bookmarks.StationNamed(_station.Name, _group) ?? _station;
        }

        private void Watch()
        {
            _reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _reload.Tick += (s, e) => { _reload.Stop(); LoadBookmarks(true); Refresh(); };
            _watcher = new FileSystemWatcher(AppPaths.Folder, "bookmarks.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            FileSystemEventHandler changed = (s, e) => _ui.Post(_ => { _reload.Stop(); _reload.Start(); }, null);
            _watcher.Changed += changed;
            _watcher.Created += changed;
            _watcher.Renamed += (s, e) => changed(s, e);
            _watcher.EnableRaisingEvents = true;
        }

        // come nel menu: prima i gruppi, poi le stazioni fuori dai gruppi
        private List<(Group group, Station station)> AllStations() =>
            _bookmarks.Groups.OrderBy(g => g.IsRoot).SelectMany(g => g.Stations.Select(s => (g, s))).ToList();

        private void RestoreStation()
        {
            var all = AllStations();
            var last = all.FirstOrDefault(x => x.group.Name == _settings.LastGroup && x.station.Name == _settings.LastStation);
            if (last.station == null) last = all.FirstOrDefault();
            _group = last.group?.Name;
            _station = last.station;
        }

        private string StationKey => _station == null ? null : _group + "\n" + _station.Name;

        private void PlayStation(string group, Station station)
        {
            _group = group;
            _station = station;
            _settings.LastGroup = group;
            _settings.LastStation = station.Name;
            _settings.Save();
            Play();
        }

        private void Play()
        {
            if (_station == null) return;
            Log.Write($"Accendo «{_station.Name}» ({_station.Url})");
            ClearTrack();
            _serviceProgram = null;
            if (_settings.StationVolumesEnabled && _settings.StationVolumes.TryGetValue(StationKey, out int volume)) _player.Volume = volume;
            _player.Play(_station.Url, _station.Direct, _station.Mirrors);
            _onAir.StartFor(_station.Url);
            UpdateShow();
            Refresh();
        }

        private void Stop()
        {
            if (_player.State == PlayerState.Stopped) return;
            Log.Write("Spengo");
            _player.Stop();
        }

        private void Step(int delta)
        {
            var all = AllStations();
            if (all.Count == 0) return;
            int i = all.FindIndex(x => x.group.Name == _group && x.station.Name == _station?.Name);
            i = i < 0 ? 0 : (i + delta + all.Count) % all.Count;
            PlayStation(all[i].group.Name, all[i].station);
        }

        private void SetVolume(int volume, bool announce)
        {
            _player.Volume = volume;
            _settings.Volume = _player.Volume;
            if (StationKey != null) _settings.StationVolumes[StationKey] = _player.Volume;
            _settings.Save();
            if (announce) _desktop.Notify($"Volume {_player.Volume}%", _station?.Name ?? "", song: true);
            Refresh();
        }

        #endregion

        #region Titoli

        private void ClearTrack() { _track = TrackInfo.Create(null, null); _cover = null; }

        private void OnState(PlayerState state)
        {
            _icon.Icon = state == PlayerState.Stopped ? _off : _on;
            if (state == PlayerState.Stopped) { ClearTrack(); _serviceProgram = null; _onAir.Stop(); }
            UpdateShow();
            Refresh();
        }

        private void OnTitle(string raw)
        {
            var info = TrackInfo.FromStreamTitle(raw);
            if (StationIn(_settings.SwappedStations)) info = info.Swapped();
            if (StationIn(_settings.IgnoredTitleStations) || info.IsFillerForStation(_station?.Name)) { ClearTrack(); Refresh(); return; }   // jingle o pubblicità
            NewTrack(info, null);
        }

        private void OnSong(string title, string artist, string cover, bool service)
        {
            if (_player.State == PlayerState.Stopped || StationIn(_settings.IgnoredTitleStations)) return;
            if (service && string.IsNullOrEmpty(artist)) { OnProgram(title, cover); return; }
            var info = TrackInfo.Create(title, artist);
            NewTrack(StationIn(_settings.SwappedStations) ? info.Swapped() : info, cover);
        }

        private void NewTrack(TrackInfo info, string cover)
        {
            if (info.IsEmpty || info.SameAs(_track)) return;
            // certe radio danno lo stesso brano due volte, nello stream e dal servizio: "Titolo (feat. X)" e "Titolo"
            if (SameSong(info, _track)) { if (cover != null) { _cover = cover; Refresh(); } return; }
            _track = info;
            _cover = cover;
            Log.Write("Brano: " + OneLine(info));
            if (_history.Record(info.Title, info.Artist, _station?.Name ?? "", DateTime.UtcNow, HistoryLimit)) SaveTracks(AppPaths.History, _history);
            Refresh();
            if (!_settings.Notifications || _station?.Notifications == false) return;
            bool favorite = _favorites.Find(info.Title, info.Artist) != null;
            string station = _station?.Name;
            _desktop.Notify((favorite ? "★ " : "") + (station ?? "RadioTray"), info.Text, true, "★ Aggiungi ai preferiti", favorite ? null : () => AddFavorite(info.Title, info.Artist, station));
        }

        private static bool SameSong(TrackInfo a, TrackInfo b)
        {
            if (a.Title.Length < 3 || b.Title.Length < 3 || !string.Equals(a.Artist, b.Artist, StringComparison.OrdinalIgnoreCase)) return false;
            string brief = a.Title.Length < b.Title.Length ? a.Title : b.Title, full = a.Title.Length < b.Title.Length ? b.Title : a.Title;
            return full.StartsWith(brief + " (", StringComparison.OrdinalIgnoreCase) || string.Equals(brief, full, StringComparison.OrdinalIgnoreCase);
        }

        private void OnProgram(string program, string cover)
        {
            if (_player.State == PlayerState.Stopped) return;
            if (program != null) ClearTrack();   // finito il brano, va in onda un programma
            _serviceProgram = program;
            UpdateShow();
            Refresh();
        }

        private void UpdateShow()
        {
            _show = null;
            if (_player.State == PlayerState.Stopped || _station == null) return;
            var radio = Shows.RadioForUrl(_schedules, _station.Url);
            if (radio != null) _show = Shows.OnAir(radio.Shows, DateTime.Now);
            if (_show == null && !string.IsNullOrEmpty(_serviceProgram))
                _show = new Show { Name = _serviceProgram, Station = _station.Name, Days = Alarm.EveryDay, BuiltIn = true, FromService = true };
        }

        private bool StationIn(List<string> list) => StationKey != null && list.Contains(StationKey);

        private void AddCurrentFavorite()
        {
            if (_track.IsEmpty) _desktop.Notify("Nessun brano da aggiungere", "Il titolo del brano non è disponibile");
            else AddFavorite(_track.Title, _track.Artist, _station?.Name);
        }

        private void AddFavorite(string title, string artist, string station)
        {
            var t = _favorites.Add(title, artist, station ?? "", DateTime.UtcNow, out bool present);
            if (!present) SaveTracks(AppPaths.Favorites, _favorites);
            _desktop.Notify(present ? "★ Già nei brani preferiti" : "★ Aggiunto ai brani preferiti", t.DisplayText);
            Refresh();
        }

        #endregion

        #region Menu

        /// <summary>Aggiorna suggerimento, menu e pannello, una volta sola anche se cambiano più cose insieme.</summary>
        private void Refresh()
        {
            if (_refreshPending || _icon == null) return;
            _refreshPending = true;
            Dispatcher.UIThread.Post(() =>
            {
                _refreshPending = false;
                string text = "RadioTray (spenta)";
                if (_player.State == PlayerState.Connecting) text = $"Connessione a {_station?.Name}…";
                else if (_player.State == PlayerState.Playing) text = _station?.Name + (!_track.IsEmpty ? "\n" + OneLine(_track) : _show != null ? "\n" + _show.Name : "");
                if (_icon.ToolTipText != text) _icon.ToolTipText = text;
                BuildMenu();
                bool on = _player.State != PlayerState.Stopped;
                _desktop.Update(new NowPlaying
                {
                    Status = on ? "Playing" : "Stopped", Title = !_track.IsEmpty ? _track.Title : on ? _show?.Name ?? "" : "", Artist = _track.Artist,
                    Station = _station?.Name ?? "", Url = _station?.Url ?? "", Cover = _cover, Volume = _player.Volume, CanPlay = _station != null,
                });
            }, DispatcherPriority.Background);
        }

        private sealed class Entry
        {
            public string Text;
            public Action Action;
            public bool Enabled = true;
            public bool? Checked;
            public List<Entry> Children;
            public string Signature => $"{Text}|{Enabled}|{Checked}" + (Children == null ? "" : "{" + string.Join("\n", Children.Select(c => c.Signature)) + "}");
        }

        private static readonly Entry Line = new Entry { Text = "-" };
        private static Entry Item(string text, Action action, bool enabled = true) => new Entry { Text = text, Action = action, Enabled = enabled && action != null };
        private static Entry Check(string text, bool on, Action action) => new Entry { Text = text, Action = action, Checked = on };
        private static Entry Sub(string text, IEnumerable<Entry> children) => new Entry { Text = text, Children = children.ToList() };
        /// <summary>"Titolo - Artista" su una riga.</summary>
        private static string OneLine(TrackInfo t) => t.Title.Length > 0 && t.Artist.Length > 0 ? t.Title + " - " + t.Artist : t.Title + t.Artist;

        private static string Short(string s) => TrackInfo.Truncate(s, MenuLineLength);

        /// <summary>Rifà il menu solo se è cambiato qualcosa: se è aperto non si chiude.</summary>
        private void BuildMenu()
        {
            var entries = Entries();
            string signature = string.Join("\n", entries.Select(e => e.Signature));
            if (signature == _menuSignature) return;
            _menuSignature = signature;
            _menu.Items.Clear();
            foreach (var e in entries) _menu.Items.Add(Native(e));
        }

        private static NativeMenuItemBase Native(Entry e)
        {
            if (e == Line) return new NativeMenuItemSeparator();
            var item = new NativeMenuItem(e.Text.Replace("_", "__")) { IsEnabled = e.Enabled };   // "_" segna la lettera di scelta rapida
            if (e.Checked.HasValue) { item.ToggleType = NativeMenuItemToggleType.CheckBox; item.IsChecked = e.Checked.Value; }
            if (e.Action != null) item.Click += (s, a) => e.Action();
            if (e.Children != null)
            {
                item.Menu = new NativeMenu();
                foreach (var c in e.Children) item.Menu.Items.Add(Native(c));
            }
            return item;
        }

        private List<Entry> Entries()
        {
            var m = new List<Entry>();
            var state = _player.State;
            if (state == PlayerState.Playing && !_track.IsEmpty)
            {
                bool favorite = _favorites.Find(_track.Title, _track.Artist) != null;
                var t = _track;
                m.Add(Sub((favorite ? "★ " : "♪ ") + Short(OneLine(t)), new[]
                {
                    favorite ? Item("★ Già nei brani preferiti", null) : Item("★ Aggiungi ai brani preferiti", AddCurrentFavorite),
                    Item("Cerca su YouTube", () => Open(FavoriteTracks.SearchUrl(new FavoriteTrack { Title = t.Title, Artist = t.Artist }, TrackSearchSite.YouTube))),
                }));
            }
            else if (state == PlayerState.Playing && _show != null)
            {
                string times = Shows.DescribeTimes(_show, DateTime.Now);
                m.Add(Item("🎙 " + Short(_show.Name) + (times == null ? "" : " · " + times), null));
            }
            if (state == PlayerState.Connecting) m.Add(Item("Connessione…", null));
            else if (_player.Format != null) m.Add(Item(_player.Format, null));
            if (m.Count > 0) m.Add(Line);

            string name = Short(_station?.Name ?? "");
            m.Add(state == PlayerState.Stopped ? Item($"▶ Accendi «{name}»", Play, _station != null) : Item($"⏹ Spegni «{name}»", Stop));
            m.Add(Item("Stazione precedente", () => Step(-1), _bookmarks.StationCount > 0));
            m.Add(Item("Stazione successiva", () => Step(+1), _bookmarks.StationCount > 0));
            m.Add(Sub($"Volume {_player.Volume}%", Enumerable.Range(0, 11).Select(i => 100 - i * 10)
                .Select(v => Item((_player.Volume == v ? "● " : "") + v + "%", () => SetVolume(v, false)))));
            m.Add(Line);

            foreach (var g in _bookmarks.Groups.Where(g => !g.IsRoot))
                m.Add(Sub(Short(g.Name), g.Stations.Count > 0 ? g.Stations.Select(s => StationItem(g, s)) : new[] { Item("(nessuna stazione)", null) }));
            foreach (var g in _bookmarks.Groups.Where(g => g.IsRoot)) m.AddRange(g.Stations.Select(s => StationItem(g, s)));
            m.Add(Line);

            var recent = _history.Tracks.Reverse().Take(15).Select(t => Item((_favorites.Find(t.Title, t.Artist) != null ? "★ " : "") + Short(t.DisplayText),
                                                                             () => AddFavorite(t.Title, t.Artist, t.Station))).ToList();
            m.Add(Sub("Ascoltati di recente (clic: ★)", recent.Count > 0 ? recent : new List<Entry> { Item("(ancora nessun brano)", null) }));
            m.Add(Item("Palinsesti di tutte le radio (sito)", () => Open(Shows.SiteUrl)));
            m.Add(Sub("Preferenze", Preferences()));
            m.Add(Item("Esci", Quit));
            return m;
        }

        private Entry StationItem(Group g, Station s) =>
            Item((g.Name == _group && s.Name == _station?.Name && _player.State != PlayerState.Stopped ? "● " : "") + Short(s.Name), () => PlayStation(g.Name, s));

        private IEnumerable<Entry> Preferences()
        {
            Entry Option(string text, bool value, Action<bool> set) => Check(text, value, () => { set(!value); _settings.Save(); Refresh(); });
            Entry PerStation(string text, List<string> list) => Check(text, StationIn(list), () => { if (!list.Remove(StationKey)) list.Add(StationKey); _settings.Save(); ClearTrack(); Refresh(); });
            yield return Option("Notifiche dei brani", _settings.Notifications, v => _settings.Notifications = v);
            yield return Option("Accendi l'ultima stazione all'avvio", _settings.PlayOnStart, v => _settings.PlayOnStart = v);
            yield return Option("Ricorda il volume di ogni stazione", _settings.StationVolumesEnabled, v => _settings.StationVolumesEnabled = v);
            if (_station != null)
            {
                yield return PerStation($"«{Short(_station.Name)}»: titolo e artista al contrario", _settings.SwappedStations);
                yield return PerStation($"«{Short(_station.Name)}»: ignora i titoli", _settings.IgnoredTitleStations);
            }
            yield return Line;
            yield return Option("Scorciatoie da tastiera", _settings.HotKeys, v =>
            {
                _settings.HotKeys = v;
                _hotKeys?.Dispose();
                _hotKeys = null;
                if (v) StartHotKeys();
            });
            yield return Sub("Elenco delle scorciatoie", HotKeys.All.Select(k => Item(k.text + (_hotKeys?.Failed.Contains(k.text) == true ? "  (usata da un altro programma)" : ""), null)));
            yield return Line;
            yield return Item("Modifica le stazioni (file di testo)", () => Open(AppPaths.Bookmarks));
            yield return Item("Apri la cartella di RadioTray", () => Open(AppPaths.Folder));
            yield return Item("Apri il registro", () => Open(AppPaths.LogFile));
            yield return Item("RadioTray " + Net.Version + " per Linux", null);
        }

        private void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { target }, UseShellExecute = false })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception) { _desktop.Notify("Impossibile aprire", target); }
        }

        #endregion
    }
}
