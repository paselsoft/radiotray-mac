using System;
using System.Collections.Generic;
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
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace RadioTray
{
    /// <summary>L'app: icona nell'area di notifica, menu, stazioni, titoli. Come TrayApp della versione per Windows, senza finestre.</summary>
    internal sealed partial class TrayApp : Application
    {
        public static readonly string[] Commands = { "play-pause", "play", "stop", "next", "previous", "volume-up", "volume-down", "favorite", "restart-audio", "status", "quit" };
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

        private string _syncKey;          // letta dal portachiavi la prima volta che serve
        private bool _syncing;
        private DateTime _nextSync = DateTime.Now.AddSeconds(15), _quietUntil;
        private SyncWindow _syncWindow;
        private FavoritesWindow _favoritesWindow;
        private SearchWindow _searchWindow;
        private StationEditor _stationEditor;
        private bool _opened;             // si ascolta un indirizzo che non è nell'elenco (ricerca, prova, Apri indirizzo)

        private NowPlayingWindow _nowPlaying;
        private bool _quitting;
        private readonly DispatcherTimer _second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };   // solo mentre il volume cala o cresce
        private DateTime? _sleepAt;
        private int _fadeFrom, _fadeTo = -1;       // sveglia: volume iniziale e finale; -1 = nessuna salita in corso
        private int _sleepVolume = -1;             // volume da rimettere dopo il calo del timer
        private DateTime _fadeStart;
        private AlarmWindow _alarmWindow;
        private BackupWindow _backupWindow;
        private UpdateWindow _updateWindow;
        private UpdateCheck.Release _release;      // versione più nuova di questa, se c'è
        private DateTime _nextUpdateCheck = DateTime.Now.AddMinutes(1);
        private readonly HashSet<string> _showAlerts = new HashSet<string>();   // avvisi già dati (programma e ora di inizio)
        private DateTime _nextSchedules = DateTime.Now.AddMinutes(2);
        private int _month = DateTime.Now.Month;
        private CancellationTokenSource _imageCts;
        private string _imageFor, _dialGroup;   // per che cosa è l'immagine mostrata; gruppo delle stazioni sulla scala
        private string _nextText, _serviceNext, _serviceCover;   // "A seguire alle 20:00: …"
        private DateTime _serviceNextStart;

        private string _group;
        private Station _station;
        private TrackInfo _track = TrackInfo.Create(null, null);
        private string _cover;
        private string _serviceProgram;   // programma dal servizio della radio (Rai, Radio Italia)
        private Show _show;

        public override void Initialize() => Styles.Add(new FluentTheme());

        public override void OnFrameworkInitializationCompleted()
        {
            _app = this;
            _ui = SynchronizationContext.Current;
            // un errore in una finestra non deve chiudere la radio: si scrive nel registro e si va avanti
            Dispatcher.UIThread.UnhandledException += (s, e) => { Log.Write("Errore in una finestra: " + e.Exception); e.Handled = true; };
            _settings = Settings.Load();
            _on = LoadIcon("accesa.png");
            _off = LoadIcon("spenta.png");
            _favorites = LoadTracks(AppPaths.Favorites);
            _history = LoadTracks(AppPaths.History);
            _schedules = Shows.ParseBuiltIn(Shows.MergeSchedules(Resource("palinsesti.json"), ReadCachedSchedules()));

            _desktop = new Desktop(_ui, c => Run(c), v => SetVolume(v, false));
            _player = new Player(_ui) { Volume = _settings.Volume };
            _player.StateChanged += OnState;
            _player.TitleReceived += OnTitle;
            _player.SongReceived += (title, artist, cover) => OnSong(title, artist, cover, false);
            _player.Finished += EpisodeFinished;
            _player.Moved += () => { SavePosition(false); UpdateNowPlaying(); };
            _player.Failed += m => _desktop.Notify(_station?.Name ?? "RadioTray", m);
            _player.Notice += m => _desktop.Notify(_station?.Name ?? "RadioTray", m);
            _onAir = new OnAirPoller(_ui);
            _onAir.Song += (title, artist, cover) => OnSong(title, artist, cover, true);
            _onAir.Program += OnProgram;
            _onAir.ProgramPath += path => { _raiPath = path; Refresh(); };
            _onAir.NextProgram += (next, start) => { _serviceNext = next; _serviceNextStart = start; UpdateShow(); Refresh(); };

            LoadBookmarks(false);
            RestoreStation();
            Watch();

            _icon = new TrayIcon { Icon = _off, ToolTipText = "RadioTray (spenta)", Menu = _menu, IsVisible = true };
            _icon.Clicked += (s, e) => Run("play-pause");
            BuildMenu();
            TrayIcon.SetIcons(this, new TrayIcons { _icon });

            var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            _second.Tick += (s, e) => Fade(DateTime.Now);
            clock.Tick += (s, e) => { CheckLibrary(); CheckAlarm(DateTime.Now); if (_sleepAt != null) Fade(DateTime.Now); if (DateTime.Now >= _nextUpdateCheck) CheckUpdates(false); CheckFollowed(DateTime.Now); if (DateTime.Now >= _nextSchedules) RefreshSchedules(); CheckMonth(); UpdateShow(); Refresh(); if (SyncEnabled && DateTime.Now >= _nextSync) SyncNow(false); };
            clock.Start();
            _term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; _ui.Post(_ => Quit(), null); });
            _int = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; _ui.Post(_ => Quit(), null); });
            ConnectDesktop();
            if (_settings.HotKeys) StartHotKeys();
            if (_settings.PlayOnStart) Play();
            if (_settings.NowPlayingVisible || _settings.NowPlayingAtLaunch) ShowNowPlaying();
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
            try { Ui.WriteText(path, tracks.ToJson()); }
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
                case "volume-up": SetVolume(UsualVolume + 5, true); break;
                case "volume-down": SetVolume(UsualVolume - 5, true); break;
                case "favorite": AddCurrentFavorite(); break;
                case "restart-audio": if (_player.State != PlayerState.Stopped) RestartAudio(); break;
                case "quit": _ui.Post(_ => Quit(), null); return "RadioTray si chiude";
                case "hello": _desktop.Notify("RadioTray è già aperto", "L'icona è nell'area di notifica del pannello"); return "RadioTray è già in esecuzione";
            }
            return Status();
        }

        private string Status()
        {
            string state = _player.State == PlayerState.Playing ? (_episode != null ? "in ascolto" : "in onda") : _player.State == PlayerState.Connecting ? "connessione" : _episode != null ? "in pausa" : "spenta";
            var lines = new List<string> { $"{_station?.Name ?? "nessuna stazione"}: {state}, volume {_player.Volume}%" };
            if (_player.Format != null) lines.Add(_player.Format);
            if (_episode != null) lines.Add($"🎧 {_episode.Title} ({EpisodeClock})");
            else if (!_track.IsEmpty) lines.Add("♪ " + OneLine(_track));
            else if (_show != null) lines.Add(_show.Name);
            return string.Join("\n", lines);
        }

        private void Quit()
        {
            Log.Write("Chiusura");
            _quitting = true;
            _nowPlaying?.Remember();
            LeaveEpisode();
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
            if (_station != null && !_opened) _station = _bookmarks.StationNamed(_station.Name, _group) ?? _station;
        }

        private void Watch()
        {
            _reload = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _reload.Tick += (s, e) =>
            {
                _reload.Stop();
                LoadBookmarks(!_syncing && DateTime.Now > _quietUntil);   // le modifiche portate dalla sincronizzazione hanno il loro avviso
                Refresh();
                if (SyncEnabled && !_syncing && StationSync.LocalChanged()) _nextSync = DateTime.Now.AddSeconds(3);   // cambiate qui: presto su GitHub
            };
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

        private string StationKey => _station == null ? null : _episode != null ? "url\npodcast" : _opened ? "url\n" + _station.Url : _group + "\n" + _station.Name;

        private void PlayStation(string group, Station station)
        {
            LeaveEpisode();
            _opened = false;
            _group = group;
            _station = station;
            _settings.LastGroup = group;
            _settings.LastStation = station.Name;
            _settings.Save();
            Play();
        }

        /// <summary>Ascolta un indirizzo che non è nell'elenco.</summary>
        private void PlayUrl(string name, string url)
        {
            LeaveEpisode();
            _opened = true;
            _group = null;
            _station = new Station { Name = string.IsNullOrEmpty(name) ? new Uri(url).Host : name, Url = url };
            Play();
        }

        private async void OpenAddress() => await Dialogs.Form(null, _on, "Apri indirizzo - RadioTray", "Ascolta",
            new[] { new Dialogs.Field { Label = "Indirizzo di uno stream o di una playlist (.pls, .m3u, .m3u8)", Value = _settings.LastOpenedUrl ?? "" } }, v =>
            {
                if (!BookmarksDocument.IsWebUrl(v[0])) return "L'indirizzo deve cominciare con http:// o https://";
                _settings.LastOpenedUrl = v[0];
                _settings.Save();
                PlayUrl(null, v[0]);
                return null;
            });

        private void ShowSearch()
        {
            if (_searchWindow == null)
            {
                _searchWindow = new SearchWindow(_on, _settings, PlayUrl, (owner, s) => AddToStations(owner, s.Name, s.Url, s));
                _searchWindow.Closed += (s, e) => _searchWindow = null;
            }
            _searchWindow.Show();
            _searchWindow.Activate();
        }

        private void ShowEditor()
        {
            if (_stationEditor == null)
            {
                string text = ReadBookmarks(out string error);
                if (text == null)
                {
                    _desktop.Notify("Il file delle stazioni ha un errore e va corretto come testo", error);
                    Open(AppPaths.Bookmarks);
                    return;
                }
                _stationEditor = new StationEditor(_on, text, SaveBookmarks, PlayUrl);
                _stationEditor.Closed += (s, e) => _stationEditor = null;
            }
            _stationEditor.Show();
            _stationEditor.Activate();
        }

        private static string ReadBookmarks(out string error)
        {
            try
            {
                string text = File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8);
                return Bookmarks.Parse(text, out error) == null ? null : text;
            }
            catch (IOException e) { error = e.Message; return null; }
        }

        /// <summary>Salva le stazioni modificate partendo da opened; se intanto ne sono arrivate altre, le unisce. Tiene una copia di prima.</summary>
        private (string error, string saved) SaveBookmarks(string opened, string edited)
        {
            if (_syncing) return ("C'è una sincronizzazione in corso: riprova tra qualche secondo", null);
            string text = BookmarksSync.MergeEdited(opened, edited, ReadBookmarks(out _));
            if (Bookmarks.Parse(text, out string error) == null) return (error, null);
            try
            {
                if (File.Exists(AppPaths.Bookmarks)) File.Copy(AppPaths.Bookmarks, AppPaths.Bookmarks + ".bak", true);
                Ui.WriteText(AppPaths.Bookmarks, text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return ("Impossibile salvare: " + e.Message, null); }
            Log.Write("Stazioni modificate");
            _quietUntil = DateTime.Now.AddSeconds(4);
            LoadBookmarks(false);
            Refresh();
            return (null, text);
        }

        /// <summary>Aggiunge una stazione all'elenco chiedendo nome e gruppo; found: per proporre il gruppo dal genere o dal paese.</summary>
        private async void AddToStations(Window owner, string name, string url, FoundStation found)
        {
            string opened = ReadBookmarks(out string problem);
            if (opened == null) { _desktop.Notify("Il file delle stazioni ha un errore", problem); return; }
            var start = BookmarksDocument.Parse(opened, out _);
            if (start.ContainsUrl(url) && await Dialogs.Ask(owner, _on, "Aggiungi alle stazioni", "Un'altra stazione ha già questo indirizzo. Aggiungerla lo stesso?", "Annulla", "Aggiungi") != 1) return;
            var groups = start.Groups.Where(g => !g.IsRoot).Select(g => g.Name).ToList();
            string suggested = (found != null ? RadioBrowser.SuggestGroup(found.Name, found.Tags, found.Country, groups) : null) ?? groups.FirstOrDefault() ?? "";
            await Dialogs.Form(owner, _on, "Aggiungi alle stazioni", "Aggiungi", new[]
            {
                new Dialogs.Field { Label = "Nome della stazione", Value = name },
                new Dialogs.Field { Label = "Gruppo (scegli o scrivi un nome nuovo)", Value = suggested, Choices = groups.Append("(senza gruppo)").ToArray() },
            }, v =>
            {
                if (_stationEditor != null) return "Prima chiudi l'editor delle stazioni";
                if (v[0].Length == 0) return "Serve un nome per la stazione";
                var doc = BookmarksDocument.Parse(opened, out _);
                string error = StationEditor.FindGroup(doc, v[1], out var group) ?? doc.AddStation(group, v[0], url, out var created) ?? Homepage(created);
                string Homepage(BookmarksDocument.DocStation s) { if (found?.Homepage != null) doc.SetHomepage(s, found.Homepage); return null; }
                if (error == null) error = SaveBookmarks(opened, doc.ToJson()).error;
                if (error != null) return error;
                _desktop.Notify("Stazione aggiunta", $"{v[0]} in \"{group.DisplayName}\"");
                if (_opened && _station?.Url == url)
                {
                    // da ora è una stazione dell'elenco
                    _opened = false;
                    _settings.LastGroup = _group = group.Name;
                    _settings.LastStation = v[0];
                    _station = _bookmarks.StationNamed(v[0], _group) ?? _station;
                    _settings.Save();
                    Refresh();
                }
                return null;
            });
        }

        private void Play()
        {
            if (_station == null) return;
            Log.Write($"Accendo «{_station.Name}» ({_station.Url})");
            ClearTrack();
            _serviceProgram = _serviceNext = _serviceCover = _raiPath = null;
            if (_settings.StationVolumesEnabled && _settings.StationVolumes.TryGetValue(StationKey, out int volume)) _player.Volume = volume;
            if (_episode != null) { StartEpisode(); _onAir.Stop(); }
            else { _player.Play(_station.Url, _station.Direct, _station.Mirrors); _onAir.StartFor(_station.Url); }
            UpdateShow();
            Refresh();
        }

        /// <summary>La stazione riparte con un lettore nuovo: come chiudere e riaprire l'app.</summary>
        private async void RestartAudio()
        {
            if (_episode != null) _episodeStart = _player.Position;
            await _player.RestartAudio();
            Play();
        }

        private void Stop()
        {
            if (_player.State == PlayerState.Stopped) return;
            Log.Write(_episode != null ? "Puntata in pausa a " + Podcasts.Clock(_player.Position) : "Spengo");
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

        /// <summary>Il volume senza il calo del timer.</summary>
        private int UsualVolume => _sleepVolume >= 0 ? _sleepVolume : _player.Volume;

        private void SetVolume(int volume, bool announce)
        {
            _fadeTo = -1;   // scelto dall'utente: la sveglia non lo cambia più
            _sleepVolume = -1;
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
            if (state == PlayerState.Stopped && _episode != null) { _episodeStart = _player.Position; SavePosition(true); }   // pausa, timer o errore: si riprende da qui
            if (state == PlayerState.Stopped) { ClearTrack(); _serviceProgram = null; _onAir.Stop(); EndSleep(); EndAlarmFade(); }
            UpdateShow();
            Refresh();
        }

        private void OnTitle(string raw)
        {
            var info = TrackInfo.FromStreamTitle(raw);
            if (StationIn(_settings.SwappedStations)) info = info.Swapped();
            if (StationIn(_settings.IgnoredTitleStations) || info.IsFillerForStation(_station?.Name)) { ClearTrack(); Refresh(); return; }   // jingle o pubblicità
            if (info.Artist == "-1") { ClearTrack(); Refresh(); return; }   // RDS, tra un brano e l'altro: "Link * -1"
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
            _serviceCover = program == null ? null : cover;
            UpdateShow();
            Refresh();
        }

        private void UpdateShow()
        {
            _show = null;
            _nextText = null;
            if (_player.State == PlayerState.Stopped || _station == null || _episode != null) return;
            var now = DateTime.Now;
            var radio = Shows.RadioForUrl(_schedules, _station.Url);
            if (radio != null) _show = Shows.OnAir(radio.Shows, DateTime.Now);
            if (_show == null && !string.IsNullOrEmpty(_serviceProgram))
                _show = new Show { Name = _serviceProgram, Station = _station.Name, Days = Alarm.EveryDay, BuiltIn = true, FromService = true, Cover = _serviceCover };
            DateTime start = default;
            var next = radio == null ? null : Shows.Next(radio.Shows, now, out start);
            if (next != null) _nextText = Shows.DescribeNext(next.Name, start, now);
            else if (_serviceNext != null && _serviceNextStart > now) _nextText = Shows.DescribeNext(_serviceNext, _serviceNextStart, now);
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
            if (!present) FavoritesChanged();
            _desktop.Notify(present ? "★ Già nei brani preferiti" : "★ Aggiunto ai brani preferiti", t.DisplayText);
            Refresh();
        }

        private void FavoritesChanged()
        {
            SaveTracks(AppPaths.Favorites, _favorites);
            var soon = DateTime.Now.AddSeconds(20);   // il brano arriva presto anche sul sito e sugli altri computer
            if (_nextSync > soon) _nextSync = soon;
            _favoritesWindow?.Refill();
            Refresh();
        }

        private void ShowFavorites()
        {
            if (_favoritesWindow == null)
            {
                _favoritesWindow = new FavoritesWindow(_on, () => _favorites, list => { _favorites.Remove(list); FavoritesChanged(); });
                _favoritesWindow.Closed += (s, e) => _favoritesWindow = null;
            }
            _favoritesWindow.Show();
            _favoritesWindow.Activate();
        }

        #endregion

        #region Sincronizzazione

        private bool SyncEnabled => !string.IsNullOrEmpty(_settings.SyncToken);

        private void ShowSync()
        {
            if (_syncWindow == null)
            {
                _syncWindow = new SyncWindow(_on, ActivateSync);
                _syncWindow.Closed += (s, e) => _syncWindow = null;
            }
            _syncWindow.Show();
            _syncWindow.Activate();
        }

        /// <summary>Prova la chiave con una sincronizzazione vera; se riesce la conserva.</summary>
        private async Task<(bool ok, string text)> ActivateSync(string key)
        {
            if (_syncing) return (false, "C'è già una sincronizzazione in corso: riprova tra poco.");
            try { StationSync.PrepareFirst(Resource("bookmarks.json")); }
            catch (IOException e) { Log.Write("Sincronizzazione: " + e.Message); }
            var (ok, text) = await RunSync(key);
            if (!ok)
            {
                _settings.SyncError = null;   // l'errore riguarda la chiave provata, che non si conserva
                if (!SyncEnabled) StationSync.Forget();
                Refresh();
                return (false, text);
            }
            _syncKey = key;
            _settings.SyncToken = await Task.Run(() => StationSync.StoreKey(key));
            _settings.Save();
            Log.Write("Sincronizzazione attivata, chiave di GitHub in: " + _settings.SyncToken);
            Refresh();
            return (true, text + (_settings.SyncToken == StationSync.InKeyring ? "\n\nLa chiave è nel portachiavi del desktop."
                : "\n\nSu questo computer non c'è un portachiavi: la chiave è in un file che può leggere solo il tuo utente."));
        }

        private async void SyncNow(bool manual)
        {
            _nextSync = DateTime.Now.AddMinutes(5);
            if (_syncing || !SyncEnabled) return;
            string before = _settings.SyncError;
            if (_syncKey == null)
            {
                _syncing = true;
                string place = _settings.SyncToken;
                _syncKey = await Task.Run(() => StationSync.ReadKey(place));
                _syncing = false;
            }
            bool ok = false;
            string text = "Il portachiavi non dà la chiave di GitHub: sbloccalo, o inseriscila di nuovo";
            if (_syncKey != null) (ok, text) = await RunSync(_syncKey);
            else { _settings.SyncError = text; _settings.Save(); Refresh(); }
            if (manual || (ok ? text != Nothing && text != Sent && _settings.Notifications : text != before))
                _desktop.Notify(ok ? "Sincronizzazione" : "Sincronizzazione non riuscita", text);
        }

        private const string Nothing = "Nessuna novità: è già tutto uguale.", Sent = "Modifiche inviate agli altri computer e al sito.";

        private async Task<(bool ok, string text)> RunSync(string key)
        {
            _syncing = true;
            Refresh();
            try
            {
                string gist = _settings.SyncGistId;
                var r = await Task.Run(() => StationSync.RunAsync(key, gist));
                _settings.SyncGistId = r.GistId;
                _settings.SyncGistUrl = r.GistUrl;
                _settings.SyncLast = FavoriteTracks.FormatDate(DateTime.UtcNow);
                _settings.SyncError = null;
                TakeSynced(r.PodcastJson, r.SeriesJson);
                if (r.TracksChanges != null) { _favorites = LoadTracks(AppPaths.Favorites); _favoritesWindow?.Refill(); }
                if (r.Changes != null) LoadBookmarks(false);
                var news = new[] { r.Changes, r.TracksChanges }.Where(x => x != null).ToList();
                return (true, news.Count > 0 ? "Arrivati: " + string.Join("; ", news) + "." : r.Created ? "Elenco salvato su GitHub: usa la stessa chiave sugli altri computer." : r.Uploaded ? Sent : Nothing);
            }
            catch (Exception e)
            {
                _settings.SyncError = e.GetBaseException().Message;
                Log.Write("Sincronizzazione non riuscita: " + _settings.SyncError);
                return (false, _settings.SyncError);
            }
            finally
            {
                _settings.Save();
                _quietUntil = DateTime.Now.AddSeconds(4);
                _syncing = false;
                Refresh();
            }
        }

        private async void DisableSync()
        {
            _settings.SyncToken = _settings.SyncGistId = _settings.SyncGistUrl = _settings.SyncError = _settings.SyncLast = null;
            _syncKey = null;
            _settings.Save();
            StationSync.Forget();
            Refresh();
            await Task.Run(StationSync.ForgetKey);
            _desktop.Notify("Sincronizzazione disattivata", "Stazioni e brani di questo computer restano; l'elenco su GitHub non si tocca.");
        }

        private Entry SyncMenu()
        {
            if (!SyncEnabled) return Item("Sincronizza con gli altri computer…", ShowSync);
            var items = new List<Entry> { Item(_syncing ? "Sincronizzazione in corso…" : "Sincronizza adesso", _syncing ? null : () => SyncNow(true)) };
            if (_settings.SyncError != null) items.Add(Item("Non riuscita: " + _settings.SyncError, null));
            else if (!string.IsNullOrEmpty(_settings.SyncLast))
            {
                var t = FavoriteTracks.ParseDate(_settings.SyncLast).ToLocalTime();
                items.Add(Item($"Ultima: {(t.Date == DateTime.Today ? "oggi" : t.ToString("d/M"))} alle {t:H:mm}", null));
            }
            if (!string.IsNullOrEmpty(_settings.SyncGistUrl)) items.Add(Item("Apri l'elenco su GitHub", () => Open(_settings.SyncGistUrl)));
            items.Add(Item("Cambia la chiave di GitHub…", ShowSync));
            items.Add(Item("Disattiva su questo computer", DisableSync));
            return Sub("Sincronizzazione" + (_settings.SyncError != null ? " ⚠" : " ✓"), items);
        }

        #endregion

        #region In riproduzione

        private void ToggleNowPlaying() { if (_nowPlaying != null) _nowPlaying.Close(); else ShowNowPlaying(); }

        private void ShowNowPlaying()
        {
            if (_nowPlaying == null)
            {
                var w = _nowPlaying = new NowPlayingWindow(_on, _settings);
                w.OptionsChanged += () => { _settings.Save(); Refresh(); };
                w.Radio.Pressed += key => { if (key == "fav") AddCurrentFavorite(); else if (key == "follow") { if (Followable) ToggleFollow(_show); } else if (key == "update") ShowUpdate(); else if (_episode != null && key != "play") SeekEpisode(EpisodePosition + (key == "prev" ? -EpisodeStep : EpisodeStep)); else Run(key == "prev" ? "previous" : key == "play" ? "play-pause" : key); };
                w.Radio.SeekTo += SeekEpisode;
                w.Radio.VolumeChanged += v => SetVolume(v, false);
                w.Radio.StationChosen += name => { var s = _bookmarks.StationNamed(name, _dialGroup); if (s != null) PlayStation(_dialGroup, s); };
                w.Closing += (s, e) => w.Remember();
                w.Closed += (s, e) =>
                {
                    _nowPlaying = null;
                    _imageFor = null;
                    _imageCts?.Cancel();
                    if (_quitting) return;   // uscendo resta "aperta" per il prossimo avvio
                    _settings.NowPlayingVisible = false;
                    _settings.Save();
                    Refresh();
                };
            }
            _settings.NowPlayingVisible = true;
            _settings.Save();
            UpdateNowPlaying();
            _nowPlaying.Show();
            _nowPlaying.Activate();
            Refresh();
        }

        private void UpdateNowPlaying()
        {
            var r = _nowPlaying?.Radio;
            if (r == null) return;
            var state = _player.State;
            var now = DateTime.Now;
            bool playing = state == PlayerState.Playing, onAir = playing && _track.IsEmpty && _show != null;
            string station = (_station?.Name ?? "") + (Fm() is string fm ? " · " + fm : ""), format = playing && _player.Format != null ? " · " + _player.Format : "";
            r.SeekMode = _episode != null;
            if (_episode != null)
            {
                r.Title = (state == PlayerState.Stopped ? "In pausa · " : state == PlayerState.Connecting ? "Connessione · " : "") + _episode.Title;
                r.Artist = _station.Name;
                r.Station = EpisodeClock + format;
            }
            else if (onAir)
            {
                string times = Shows.DescribeTimes(_show, now);
                r.Title = _show.Name;
                r.Artist = _show.Subtitle + (times != null ? " · " + times : "");
                r.Station = station + (_nextText != null ? " · " + _nextText : "") + format;
            }
            else
            {
                r.Title = playing && !_track.IsEmpty ? _track.Title : state == PlayerState.Connecting ? "Connessione…" : playing ? "In riproduzione" : "Radio spenta";
                r.Artist = playing ? _track.Artist : "";
                r.Station = station + (playing && _show != null ? " · " + _show.Name : "") + format;
            }
            r.Active = state != PlayerState.Stopped;
            r.CanFavorite = playing && !_track.IsEmpty;
            r.Favorite = r.CanFavorite && _favorites.Find(_track.Title, _track.Artist) != null;
            r.Follow = playing && Followable ? _settings.FollowedShows.Contains(Shows.FollowKey(_show)) : (bool?)null;
            r.Volume = _player.Volume;
            r.UpdateTitle = _release == null ? "" : "Aggiorna a " + _release.WindowsVersion;
            r.HasStations = _bookmarks.StationCount > 0;
            // sulla scala: il gruppo in ascolto, o il primo che ha stazioni
            var group = _bookmarks.Groups.FirstOrDefault(g => !_opened && g.Name == _group && g.Stations.Count > 0) ?? _bookmarks.Groups.FirstOrDefault(g => g.Stations.Count > 0);
            _dialGroup = group?.Name;
            r.Stations = group?.Stations.Select(s => s.Name).ToList() ?? new List<string>();
            r.Current = !_opened && _dialGroup == _group && _station != null ? group?.Stations.FindIndex(s => s.Name == _station.Name) ?? -1 : -1;
            // seconda scala: l'orario del programma in onda
            r.ScaleAt = -1;
            r.ScaleSeconds = _episode != null ? EpisodeDuration : 0;
            if (r.ScaleSeconds > 0)
            {
                r.ScaleStart = Podcasts.Clock(EpisodePosition);
                r.ScaleEnd = Podcasts.Clock(r.ScaleSeconds);
                r.ScaleAt = EpisodePosition / r.ScaleSeconds;
            }
            if (playing && _show != null && Shows.SlotOnAir(_show, now) is (int a, int b))
            {
                int length = (b - a + 1440) % 1440, passed = (now.Hour * 60 + now.Minute - a + 1440) % 1440;
                if (length == 0) length = 1440;
                string Hm(int m) => $"{(m == 1440 ? 24 : m / 60 % 24)}:{m % 60:00}";
                r.ScaleStart = Hm(a);
                r.ScaleEnd = Hm(b);
                r.ScaleAt = (double)passed / length;
            }
            r.Reload();
            RefreshImage();
        }

        /// <summary>Copertina del brano o del programma, altrimenti il logo della stazione; si cerca solo quando cambia qualcosa.</summary>
        private async void RefreshImage()
        {
            bool playing = _player.State == PlayerState.Playing;
            var track = _track;
            var show = playing && track.IsEmpty ? _show : null;
            var station = _station;
            var episode = _episode;
            string cover = _cover, key = $"{station?.Url}|{(playing ? track.Text : "")}|{(playing ? cover : "")}|{show?.Name}|{show?.Cover}";
            if (key == _imageFor) return;
            _imageFor = key;
            _imageCts?.Cancel();
            var cts = _imageCts = new CancellationTokenSource();
            try
            {
                byte[] data = await Task.Run(async () =>
                {
                    byte[] d = null;
                    if (episode != null)
                    {
                        foreach (string url in new[] { station.Image, episode.PodcastImage })
                            if (d == null && !string.IsNullOrEmpty(url)) d = await ImageCache.CoverAsync(null, null, url, cts.Token).ConfigureAwait(false);
                        return d;
                    }
                    if (playing && !track.IsEmpty) d = await ImageCache.CoverAsync(track.Title, track.Artist, cover, cts.Token).ConfigureAwait(false);
                    if (d == null && show != null && !string.IsNullOrEmpty(show.Cover)) d = await ImageCache.CoverAsync(null, null, show.Cover, cts.Token).ConfigureAwait(false);
                    if (d == null && show != null && show.BuiltIn) d = await ImageCache.ShowCoverAsync(show, cts.Token).ConfigureAwait(false);
                    if (d == null && station != null) d = await ImageCache.LogoAsync(station.Name, station.Url, station.Image, cts.Token).ConfigureAwait(false);
                    return d;
                });
                if (cts.IsCancellationRequested || _nowPlaying == null) return;
                var old = _nowPlaying.Radio.Artwork;
                _nowPlaying.Radio.Artwork = ImageCache.ToImage(data);
                _nowPlaying.Radio.Reload();
                old?.Dispose();
            }
            catch (OperationCanceledException) { }
        }

        #endregion

        #region Timer e radiosveglia

        public static string DayText(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        private const int SleepFadeSeconds = 30, AlarmFadeSeconds = 120;

        private void StartSleep(int minutes)
        {
            if (_player.State == PlayerState.Stopped) Play();
            EndSleep();
            _sleepAt = DateTime.Now.AddMinutes(minutes);
            Log.Write($"Timer di spegnimento: {minutes} minuti");
            _desktop.Notify("Timer di spegnimento", $"La radio si spegne alle {_sleepAt:HH:mm}");
            Refresh();
        }

        /// <summary>Toglie il timer e rimette il volume di prima, se stava calando.</summary>
        private void EndSleep()
        {
            _sleepAt = null;
            if (_sleepVolume >= 0) _player.Volume = _sleepVolume;
            _sleepVolume = -1;
        }

        /// <summary>La radio si spegne mentre la sveglia alza il volume: la prossima volta si riparte da quello abituale.</summary>
        private void EndAlarmFade()
        {
            if (_fadeTo >= 0) _player.Volume = _fadeTo;
            _fadeTo = -1;
        }

        /// <summary>Il volume che cala negli ultimi 30 secondi del timer, o che cresce con la sveglia. Le impostazioni non cambiano.</summary>
        private void Fade(DateTime now)
        {
            if (_sleepAt is DateTime end)
            {
                double left = (end - now).TotalSeconds;
                if (left <= 0)
                {
                    Log.Write("Timer di spegnimento: radio spenta");
                    int volume = _sleepVolume;
                    _player.Stop();   // prima si spegne, poi OnState rimette il volume
                    if (volume >= 0) _player.Volume = volume;
                    _desktop.Notify("Timer di spegnimento", "Radio spenta. Buonanotte!");
                }
                else if (left <= SleepFadeSeconds)
                {
                    if (_sleepVolume < 0) _sleepVolume = _player.Volume;
                    _player.Volume = (int)Math.Round(_sleepVolume * left / SleepFadeSeconds);
                }
                else if (left <= SleepFadeSeconds + 25) _second.Start();   // il prossimo giro da 20 secondi arriverebbe tardi
            }
            else if (_fadeTo >= 0)
            {
                double part = Math.Min(1, (now - _fadeStart).TotalSeconds / AlarmFadeSeconds);
                _player.Volume = (int)Math.Round(_fadeFrom + (_fadeTo - _fadeFrom) * part);
                if (part >= 1) _fadeTo = -1;
            }
            if (_sleepAt == null && _fadeTo < 0) _second.Stop();
            Refresh();
        }

        private void CheckAlarm(DateTime now)
        {
            if (!_settings.AlarmEnabled) return;
            DateTime? last = DateTime.TryParseExact(_settings.AlarmLastFired, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : (DateTime?)null;
            if (!Alarm.ShouldFire(now, _settings.AlarmMinutes, _settings.AlarmDays, last)) return;
            _settings.AlarmLastFired = DayText(now);
            _settings.Save();
            var station = _bookmarks.StationNamed(_settings.AlarmStation, _settings.AlarmGroup);
            if (station == null) { _desktop.Notify("⏰ Radiosveglia", $"La stazione «{_settings.AlarmStation}» non è più nell'elenco"); return; }
            Log.Write($"Radiosveglia: accendo «{station.Name}»");
            EndSleep();
            PlayStation(_settings.AlarmGroup, station);   // mette il volume di questa stazione, se ce n'è uno
            if (_settings.AlarmFadeIn)
            {
                _fadeTo = _player.Volume;
                _fadeFrom = Math.Max(1, _fadeTo / 10);
                _fadeStart = now;
                _player.Volume = _fadeFrom;
                _second.Start();
            }
            _desktop.Notify("⏰ Radiosveglia", "Buongiorno! " + station.Name, false, "Spegni", Stop);
        }

        private void ShowAlarm()
        {
            var stations = AllStations().Select(x => (x.group.Name, x.station.Name)).ToList();
            if (stations.Count == 0) { _desktop.Notify("Radiosveglia", "Non ci sono stazioni da scegliere"); return; }
            if (_alarmWindow == null)
            {
                _alarmWindow = new AlarmWindow(_on, _settings, stations, _group, _station?.Name, () =>
                {
                    var next = _settings.AlarmEnabled ? Alarm.NextFire(DateTime.Now, _settings.AlarmMinutes, _settings.AlarmDays) : null;
                    _desktop.Notify(_settings.AlarmEnabled ? "⏰ Radiosveglia attiva" : "Radiosveglia spenta",
                                    next == null ? "" : $"{_settings.AlarmStation}, {next.Value.ToString("dddd d MMMM, HH:mm", System.Globalization.CultureInfo.GetCultureInfo("it-IT"))}");
                    Refresh();
                });
                _alarmWindow.Closed += (s, e) => _alarmWindow = null;
            }
            _alarmWindow.Show();
            _alarmWindow.Activate();
        }

        private Entry SleepMenu()
        {
            var items = new List<Entry>();
            string title = "Timer di spegnimento";
            if (_sleepAt is DateTime at)
            {
                title += $": {Math.Max(1, (int)Math.Ceiling((at - DateTime.Now).TotalMinutes))} min";
                items.Add(Item($"Annulla (spegne alle {at:HH:mm})", () => { EndSleep(); Refresh(); }));
                items.Add(Line);
            }
            foreach (var (minutes, text) in new[] { (15, "15 minuti"), (30, "30 minuti"), (45, "45 minuti"), (60, "1 ora"), (90, "1 ora e mezza"), (120, "2 ore") })
                items.Add(Item(text, () => StartSleep(minutes), _station != null));
            return Sub(title, items);
        }

        #endregion

        #region Backup e nuove versioni

        private void ShowBackup()
        {
            if (_backupWindow == null)
            {
                _backupWindow = new BackupWindow(_on, CurrentBackup, MergeBackup,
                    () => PlaylistParser.ToM3u(AllStations().Select(x => new KeyValuePair<string, string>(x.station.Name, x.station.Url)).ToList()));
                _backupWindow.Closed += (s, e) => _backupWindow = null;
            }
            _backupWindow.Show();
            _backupWindow.Activate();
        }

        /// <summary>Lo stesso formato di Mac e Windows, con i nomi delle impostazioni della versione per Mac.</summary>
        private Backup CurrentBackup()
        {
            var b = new Backup { AppVersion = "Linux " + Net.Version, Created = DateTime.UtcNow, Favorites = _favorites, History = _history };
            if (ReadBookmarks(out _) is string text) b.Bookmarks = Json.Parse(text) as List<object>;
            List<object> L(IEnumerable<string> l) => l.Cast<object>().ToList();
            b.Settings[Backup.KeyVolume] = _settings.Volume;
            b.Settings[Backup.KeyNotifications] = _settings.Notifications;
            if (_settings.LastGroup != null) b.Settings[Backup.KeyLastGroup] = _settings.LastGroup;
            if (_settings.LastStation != null) b.Settings[Backup.KeyLastStation] = _settings.LastStation;
            if (_settings.LastOpenedUrl != null) b.Settings[Backup.KeyLastUrl] = _settings.LastOpenedUrl;
            b.Settings[Backup.KeySwapped] = L(_settings.SwappedStations);
            b.Settings[Backup.KeyIgnored] = L(_settings.IgnoredTitleStations);
            b.Settings["hot-keys"] = _settings.HotKeys;
            b.Settings["shows"] = _settings.Shows.Select(Shows.ShowToJson).Cast<object>().ToList();
            b.Settings["followed-shows"] = L(_settings.FollowedShows);
            b.Settings["show-alert-minutes"] = _settings.ShowAlertMinutes;
            b.Settings["alarm-enabled"] = _settings.AlarmEnabled;
            b.Settings["alarm-minutes"] = _settings.AlarmMinutes;
            b.Settings["alarm-days"] = _settings.AlarmDays;
            if (_settings.AlarmGroup != null) b.Settings["alarm-group"] = _settings.AlarmGroup;
            if (_settings.AlarmStation != null) b.Settings["alarm-station"] = _settings.AlarmStation;
            b.Settings["alarm-fade-in"] = _settings.AlarmFadeIn;
            return b;
        }

        /// <summary>Aggiunge quello che manca, non toglie niente; restituisce il riassunto.</summary>
        private string MergeBackup(Backup b)
        {
            int stations = 0;
            string problem = null;
            if (b.Bookmarks != null)
            {
                string opened = ReadBookmarks(out problem);
                if (opened != null)
                {
                    var doc = BookmarksDocument.Parse(opened, out _);
                    stations = doc.Merge(Bookmarks.Parse(Json.Write(b.Bookmarks), out _));
                    if (stations > 0) problem = SaveBookmarks(opened, doc.ToJson()).error;
                    if (problem != null) stations = 0;
                }
            }
            int favorites = _favorites.Merge(b.Favorites);
            if (favorites > 0) FavoritesChanged();
            int history = _history.Merge(b.History);
            while (_history.Tracks.Count > HistoryLimit) _history.Remove(new[] { _history.Tracks[0] });
            if (history > 0) SaveTracks(AppPaths.History, _history);
            foreach (var show in Shows.ShowsFromJson(b.Settings.TryGetValue("shows", out var v) ? v : null))   // qui non si usano ancora, ma non vanno persi
                if (!_settings.Shows.Any(x => x.Name == show.Name && x.Group == show.Group && x.Station == show.Station)) _settings.Shows.Add(show);
            void Add(List<string> to, string key) => to.AddRange(b.SettingStrings(key).Where(k => !to.Contains(k)).ToList());
            Add(_settings.SwappedStations, Backup.KeySwapped);
            Add(_settings.IgnoredTitleStations, Backup.KeyIgnored);
            Add(_settings.FollowedShows, "followed-shows");
            _settings.Save();
            Refresh();
            Log.Write($"Backup importato: {stations} stazioni, {favorites} preferiti, {history} ascoltati");
            return $"Importati: {stations} stazioni nuove, {favorites} brani preferiti nuovi, {history} ascoltati di recente." + (problem == null ? "" : "\nLe stazioni no: " + problem);
        }

        /// <summary>Guarda su GitHub se c'è una versione più nuova: una volta al giorno, o quando lo si chiede.</summary>
        private async void CheckUpdates(bool manual)
        {
            _nextUpdateCheck = DateTime.Now.AddHours(6);
            if (!manual)
            {
                DateTime? last = string.IsNullOrEmpty(_settings.LastUpdateCheck) ? (DateTime?)null : FavoriteTracks.ParseDate(_settings.LastUpdateCheck);
                if (!_settings.CheckUpdates || !UpdateCheck.IsDue(last, DateTime.UtcNow)) return;
            }
            try
            {
                string json = await Task.Run(() => ImageCache.GetString(UpdateCheck.LatestReleaseUrl, CancellationToken.None));
                if (json == null) throw new NetException("GitHub non risponde come previsto");
                _settings.LastUpdateCheck = FavoriteTracks.FormatDate(DateTime.UtcNow);
                _settings.Save();
                var release = UpdateCheck.ParseLinux(json, UpdateWindow.Extension);
                _release = release != null && UpdateCheck.IsNewer(release.WindowsVersion, Net.Version) ? release : null;
                Refresh();
                if (_release == null) { UpdateWindow.Clean(); if (manual) _desktop.Notify("RadioTray è aggiornata", $"Hai l'ultima versione per Linux ({Net.Version})"); return; }
                Log.Write("Nuova versione disponibile: " + _release.WindowsVersion);
                if (manual) ShowUpdate();
                else _desktop.Notify($"È disponibile RadioTray {_release.WindowsVersion}", $"Hai la {Net.Version}", false, "Aggiorna…", ShowUpdate);
            }
            catch (Exception e) when (e is NetException || e is IOException || e is System.Net.Http.HttpRequestException || e is OperationCanceledException)
            {
                Log.Write("Controllo della nuova versione non riuscito: " + e.Message);
                if (manual) _desktop.Notify("Controllo non riuscito", e.Message);
            }
        }

        private void ShowUpdate()
        {
            if (_release == null) return;
            if (_updateWindow == null)
            {
                _updateWindow = new UpdateWindow(_on, _release);
                _updateWindow.Closed += (s, e) => _updateWindow = null;
            }
            _updateWindow.Show();
            _updateWindow.Activate();
        }

        #endregion

        #region Palinsesti e programmi seguiti

        private static string SchedulesCache => Path.Combine(AppPaths.Folder, "palinsesti.json");
        private static string ReadCachedSchedules() { try { return File.Exists(SchedulesCache) ? File.ReadAllText(SchedulesCache) : null; } catch (IOException) { return null; } }

        /// <summary>I palinsesti aggiornati, da GitHub una volta al giorno; se non risponde restano quelli che ci sono.</summary>
        private async void RefreshSchedules()
        {
            _nextSchedules = DateTime.Now.AddHours(24);
            try
            {
                string text = await Task.Run(() => ImageCache.GetString(Shows.OnlineUrl, CancellationToken.None));
                if (text == null || text == ReadCachedSchedules()) return;
                if (Shows.ParseBuiltIn(text).Count == 0) { Log.Write("Palinsesti da GitHub non validi: si tengono quelli di prima"); return; }
                Ui.WriteText(SchedulesCache, text);
                _schedules = Shows.ParseBuiltIn(Shows.MergeSchedules(Resource("palinsesti.json"), text));
                Log.Write("Palinsesti aggiornati da GitHub");
                UpdateShow();
                Refresh();
            }
            catch (Exception e) when (e is NetException || e is IOException || e is System.Net.Http.HttpRequestException) { Log.Write("Palinsesti non aggiornati: " + e.Message); }
        }

        /// <summary>Il programma in onda si può seguire: è in un palinsesto, non solo un nome mandato dalla radio.</summary>
        private bool Followable => _show != null && !_show.FromService;

        private Entry FollowEntry(Show show) =>
            Item(_settings.FollowedShows.Contains(Shows.FollowKey(show)) ? "★ Programma seguito (clic: non seguire più)" : "☆ Segui questo programma", () => ToggleFollow(show));

        private void ToggleFollow(Show show)
        {
            string key = Shows.FollowKey(show);
            bool on = !_settings.FollowedShows.Remove(key);
            if (on) _settings.FollowedShows.Add(key);
            _settings.Save();
            _desktop.Notify(on ? "★ Programma seguito" : "Programma non più seguito",
                            show.Name + (on ? ": ti avviso " + (_settings.ShowAlertMinutes == 0 ? "quando inizia" : $"{_settings.ShowAlertMinutes} minuti prima") : ""));
            Refresh();
        }

        /// <summary>Avvisa poco prima che inizi un programma seguito, se non si sta già ascoltando quella radio.</summary>
        private void CheckFollowed(DateTime now)
        {
            if (_settings.FollowedShows.Count == 0) return;
            foreach (var (show, start) in Shows.DueAlerts(_schedules.SelectMany(r => r.Shows), _settings.FollowedShows, now, _settings.ShowAlertMinutes))
            {
                if (!_showAlerts.Add(Shows.FollowKey(show) + "\n" + start.Ticks)) continue;
                var radio = _schedules.FirstOrDefault(r => r.Shows.Contains(show));
                if (_player.State != PlayerState.Stopped && _station != null && Shows.RadioForUrl(_schedules, _station.Url) == radio) continue;
                var target = AllStations().FirstOrDefault(x => Shows.RadioForUrl(_schedules, x.station.Url) == radio);
                Log.Write($"Avviso del programma seguito: {show.Name} alle {start:HH:mm}");
                _desktop.Notify("🎙 " + show.Name, Shows.DescribeAlert(show.Station, start, now), false, "▶ Ascolta", target.station == null ? null : () => PlayStation(target.group.Name, target.station));
            }
        }

        /// <summary>A mezzanotte del primo del mese cambia la skin.</summary>
        private void CheckMonth()
        {
            if (_month == DateTime.Now.Month) return;
            _month = DateTime.Now.Month;
            _nowPlaying?.ApplyOptions();
        }

        /// <summary>"FM 90.3", se si è scelto il luogo e la radio ha le frequenze.</summary>
        private string Fm()
        {
            if (string.IsNullOrEmpty(_settings.FmPlace) || _station == null) return null;
            return Shows.DescribeFm(Shows.FmFor(Shows.RadioForUrl(_schedules, _station.Url), _settings.FmPlace, out _), false);
        }

        private Entry TodayMenu()
        {
            var radio = _station == null ? null : Shows.RadioForUrl(_schedules, _station.Url);
            var today = radio == null ? null : Shows.Today(radio.Shows, DateTime.Now);
            if (today == null || today.Count == 0) return null;
            return Sub("Palinsesto di oggi (clic: segui)", today.Select(x =>
            {
                string text = $"{x.minute / 60}:{x.minute % 60:00}  {(_settings.FollowedShows.Contains(Shows.FollowKey(x.show)) ? "★ " : "")}{Short(x.show.Name)}";
                return ReplayEntry(x.show) is Entry replay ? Sub(text, new[] { FollowEntry(x.show), replay }) : Item(text, () => ToggleFollow(x.show));
            }));
        }

        private Entry FollowedMenu()
        {
            var list = _settings.FollowedShows.OrderBy(Shows.FollowLabel, StringComparer.CurrentCultureIgnoreCase)
                .Select(k => Item("★ " + Short(Shows.FollowLabel(k)), () => { _settings.FollowedShows.Remove(k); _settings.Save(); Refresh(); })).ToList();
            bool any = list.Count > 0;
            if (!any) list.Add(Item("Nessuno: scegline uno dal Palinsesto di oggi", null));
            list.Add(Line);
            list.Add(Sub("Quando avvisare", new[] { 0, 5, 10, 15 }.Select(m => Item((_settings.ShowAlertMinutes == m ? "● " : "") + (m == 0 ? "All'inizio" : $"{m} minuti prima"),
                                                                                     () => { _settings.ShowAlertMinutes = m; _settings.Save(); Refresh(); }))));
            return Sub(any ? $"Programmi seguiti ({_settings.FollowedShows.Count}, clic: togli)" : "Programmi seguiti", list);
        }

        private Entry FmMenu()
        {
            Entry Place(string code, string name) => Item((string.IsNullOrEmpty(_settings.FmPlace) ? code == null : _settings.FmPlace == code) ? "● " + name : name,
                                                          () => { _settings.FmPlace = code; _settings.Save(); Refresh(); });
            return Sub("Frequenze FM", new[] { Place(null, "Non mostrarle") }.Concat(Shows.FmPlaces.Select(p => Place(p.code, p.name))));
        }

        private Entry LookMenu()
        {
            string look = NowPlayingWindow.LookOf(_settings);
            Entry Choice(string text, string value) => Item((look == value ? "● " : "") + text, () => { _settings.Skin = value; _settings.Save(); _nowPlaying?.ApplyOptions(); Refresh(); });
            return Sub("Aspetto della finestra In riproduzione", NowPlayingWindow.Looks().Select(l => l.text == null ? Line : Choice(l.text, l.value))
                .Append(Sub("Skin di un mese fisso", MonthSkin.All.Select(k => Choice($"{k.Name} ({k.Theme})", k.Month.ToString())))));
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
                if (_episode != null) text = (_player.State == PlayerState.Stopped ? "In pausa: " : "") + _station.Name + "\n" + _episode.Title;
                else if (_player.State == PlayerState.Connecting) text = $"Connessione a {_station?.Name}…";
                else if (_player.State == PlayerState.Playing) text = _station?.Name + (!_track.IsEmpty ? "\n" + OneLine(_track) : _show != null ? "\n" + _show.Name : "");
                if (_icon.ToolTipText != text) _icon.ToolTipText = text;
                BuildMenu();
                UpdateNowPlaying();
                bool on = _player.State != PlayerState.Stopped;
                _desktop.Update(new NowPlaying
                {
                    Status = on ? "Playing" : _episode != null ? "Paused" : "Stopped", Title = _episode != null ? _episode.Title : !_track.IsEmpty ? _track.Title : on ? _show?.Name ?? "" : "", Artist = _track.Artist,
                    Station = _station?.Name ?? "", Url = _station?.Url ?? "", Cover = _episode != null ? _station.Image : _cover, Volume = _player.Volume, CanPlay = _station != null,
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
                string text = "🎙 " + Short(_show.Name) + (times == null ? "" : " · " + times);
                var show = _show;
                var about = new List<Entry>();
                if (Followable) about.Add(FollowEntry(show));
                if (ReplayEntry(show) is Entry replay) about.Add(replay);
                m.Add(about.Count == 0 ? Item(text, null) : Sub(text, about));
                if (_nextText != null) m.Add(Item(Short(_nextText), null));
            }
            if (state == PlayerState.Connecting) m.Add(Item("Connessione…", null));
            else if (_player.Format != null) m.Add(Item(_player.Format, null));
            if (m.Count > 0) m.Add(Line);

            string name = Short(_station?.Name ?? "");
            if (_episode != null) m.AddRange(EpisodeEntries());
            else m.Add(state == PlayerState.Stopped ? Item($"▶ Accendi «{name}»", Play, _station != null) : Item($"⏹ Spegni «{name}»", Stop));
            if (state != PlayerState.Stopped) m.Add(Item("Non si sente? Riavvia l'audio", RestartAudio));
            if (_episode == null) m.Add(Item("Stazione precedente", () => Step(-1), _bookmarks.StationCount > 0));
            if (_episode == null) m.Add(Item("Stazione successiva", () => Step(+1), _bookmarks.StationCount > 0));
            m.Add(Sub($"Volume {_player.Volume}%", Enumerable.Range(0, 11).Select(i => 100 - i * 10)
                .Select(v => Item((_player.Volume == v ? "● " : "") + v + "%", () => SetVolume(v, false)))));
            m.Add(Line);

            foreach (var g in _bookmarks.Groups.Where(g => !g.IsRoot))
                m.Add(Sub(Short(g.Name), g.Stations.Count > 0 ? g.Stations.Select(s => StationItem(g, s)) : new[] { Item("(nessuna stazione)", null) }));
            foreach (var g in _bookmarks.Groups.Where(g => g.IsRoot)) m.AddRange(g.Stations.Select(s => StationItem(g, s)));
            m.Add(Line);
            m.Add(Item("Cerca stazioni…", ShowSearch));
            m.Add(Item("Modifica stazioni…", ShowEditor));
            m.Add(Item("Apri indirizzo…", OpenAddress));
            if (_opened && _episode == null) m.Add(Item($"Aggiungi «{Short(_station.Name)}» alle stazioni…", () => AddToStations(null, _station.Name, _station.Url, null)));
            m.Add(Line);

            var recent = _history.Tracks.Reverse().Take(15).Select(t => Item((_favorites.Find(t.Title, t.Artist) != null ? "★ " : "") + Short(t.DisplayText),
                                                                             () => AddFavorite(t.Title, t.Artist, t.Station))).ToList();
            m.Add(Sub("Ascoltati di recente (clic: ★)", recent.Count > 0 ? recent : new List<Entry> { Item("(ancora nessun brano)", null) }));
            m.Add(Item("Brani preferiti…", ShowFavorites));
            m.Add(PodcastsMenu());
            m.Add(SeriesMenu());
            m.Add(Item((_nowPlaying != null ? "● " : "") + "Finestra In riproduzione", ToggleNowPlaying));
            if (TodayMenu() is Entry today) m.Add(today);
            m.Add(FollowedMenu());
            m.Add(Item("Palinsesti di tutte le radio (sito)", () => Open(Shows.SiteUrl)));
            m.Add(SleepMenu());
            m.Add(Item(_settings.AlarmEnabled ? $"⏰ Radiosveglia: {Alarm.DescribeMinutes(_settings.AlarmMinutes)}, {Alarm.DescribeDays(_settings.AlarmDays)}…" : "Radiosveglia…", ShowAlarm));
            m.Add(SyncMenu());
            if (_release != null) m.Add(Item($"⬆ Aggiorna a RadioTray {_release.WindowsVersion}…", ShowUpdate));
            m.Add(Sub("Preferenze", Preferences()));
            m.Add(Item("Esci", Quit));
            return m;
        }

        private Entry StationItem(Group g, Station s) =>
            Item((!_opened && g.Name == _group && s.Name == _station?.Name && _player.State != PlayerState.Stopped ? "● " : "") + Short(s.Name), () => PlayStation(g.Name, s));

        private IEnumerable<Entry> Preferences()
        {
            Entry Option(string text, bool value, Action<bool> set) => Check(text, value, () => { set(!value); _settings.Save(); Refresh(); });
            Entry PerStation(string text, List<string> list) => Check(text, StationIn(list), () => { if (!list.Remove(StationKey)) list.Add(StationKey); _settings.Save(); ClearTrack(); Refresh(); });
            yield return Option("Notifiche dei brani", _settings.Notifications, v => _settings.Notifications = v);
            yield return Check("Avvia RadioTray con il desktop", Startup.IsEnabled, () => { Startup.Set(!Startup.IsEnabled); Refresh(); });
            yield return Option("Accendi l'ultima stazione all'avvio", _settings.PlayOnStart, v => _settings.PlayOnStart = v);
            yield return Option("Ricorda il volume di ogni stazione", _settings.StationVolumesEnabled, v => _settings.StationVolumesEnabled = v);
            if (_station != null && _episode == null)
            {
                yield return PerStation($"«{Short(_station.Name)}»: titolo e artista al contrario", _settings.SwappedStations);
                yield return PerStation($"«{Short(_station.Name)}»: ignora i titoli", _settings.IgnoredTitleStations);
            }
            yield return Line;
            yield return LookMenu();
            yield return Option("Apri la finestra In riproduzione all'avvio", _settings.NowPlayingAtLaunch, v => { _settings.NowPlayingAtLaunch = v; _nowPlaying?.ApplyOptions(); });
            yield return FmMenu();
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
            yield return Item("Backup…", ShowBackup);
            yield return Option("Avvisami quando c'è una nuova versione", _settings.CheckUpdates, v => _settings.CheckUpdates = v);
            yield return Item("Controlla ora se c'è una nuova versione", () => CheckUpdates(true));
            yield return Line;
            yield return Item("Apri il file delle stazioni (testo)", () => Open(AppPaths.Bookmarks));
            yield return Item("Apri la cartella di RadioTray", () => Open(AppPaths.Folder));
            yield return Item("Apri il registro", () => Open(AppPaths.LogFile));
            yield return Item("RadioTray " + Net.Version + " per Linux", null);
        }

        private void Open(string target) { if (!Ui.Open(target)) _desktop.Notify("Impossibile aprire", target); }

        #endregion
    }
}
