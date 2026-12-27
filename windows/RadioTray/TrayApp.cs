using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>L'icona nell'area di notifica con il suo menu: l'equivalente dell'icona nella barra dei menu del Mac.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private const int MenuLineLength = 60;

        private readonly SynchronizationContext _ui;
        private readonly NotifyIcon _icon;
        private readonly ContextMenuStrip _menu;
        private readonly Player _player;
        private readonly Settings _settings;
        private Bookmarks _bookmarks = new Bookmarks();
        private FileSystemWatcher _watcher;
        private readonly System.Windows.Forms.Timer _reloadTimer = new System.Windows.Forms.Timer { Interval = 700 };
        private bool _diagnosing;

        // la stazione attuale (anche quando è spenta: è quella che si riaccende)
        private string _group, _station, _url;
        private bool _direct, _notifications = true;
        private List<string> _mirrors = new List<string>();
        private Episode _episode;   // in ascolto una puntata di un podcast (Riascolta), non una stazione
        private double _episodeStart;   // da dove (ri)partire nella puntata, in secondi
        private EpisodePositions _episodePositions = EpisodePositions.Parse(ReadText(EpisodePositionsPath));
        private DateTime _lastPositionSave;
        private string _raiProgramPath;   // pagina RaiPlay Sound del programma Rai in onda (per Riascolta)
        private static string EpisodePositionsPath => Path.Combine(AppPaths.Folder, "posizioni-puntate.json");
        // podcast del sito dei podcast: elenco (ogni ora dal sito) e stato condiviso con il sito (posizioni, ascoltate, coda)
        private PodcastState _podcastState = PodcastState.Parse(ReadText(AppPaths.Podcasts));
        private List<PodcastShow> _podcastShows;
        private DateTime _podcastsLoadedAt;
        private Task _podcastsLoading;
        private long _podcastsAddedAt;
        // serie TV del sito delle serie: catalogo, episodi delle serie seguite, stato condiviso (seguite, viste)
        private SeriesState _seriesState = SeriesState.Parse(ReadText(AppPaths.Series));
        private Dictionary<string, SeriesTitle> _seriesTitles;
        private DateTime _seriesCatalogAt;
        private readonly Dictionary<string, List<SeriesEpisode>> _seriesEpisodes = new Dictionary<string, List<SeriesEpisode>>();
        private DateTime _seriesCheckedAt;
        private bool _seriesLoading;
        private static string SeriesKnownPath => Path.Combine(AppPaths.Folder, "serie-episodi-noti.json");
        private Dictionary<string, object> _seriesKnown;   // {"known": {episodio: quando comparso (0 = c'era già)}, "checked": [serie], "notified": [episodi]}   // i podcast aggiunti dal sito (Scopri) com'erano all'ultimo caricamento
        private static string ReadText(string path) { try { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null; } catch (Exception) { return null; } }
        private readonly Dictionary<string, (DateTime at, List<Episode> list)> _episodes = new Dictionary<string, (DateTime, List<Episode>)>();
        private bool _openedUrl;   // aperta con "Apri indirizzo…", non è nell'elenco
        private TrackInfo _track = TrackInfo.Create(null, null);
        private readonly OnAirPoller _onAir;
        private FavoriteTracks _favorites = new FavoriteTracks();
        private FavoriteTracks _history = new FavoriteTracks();
        private FavoritesWindow _favoritesWindow;
        private SearchWindow _searchWindow;
        private StationEditor _stationEditor;
        private TrackInfo _balloonTrack;      // brano dell'ultima notifica: un clic lo aggiunge ai preferiti
        private Action _balloonListen;        // avviso di un programma seguito: un clic accende la radio
        private readonly HashSet<string> _showAlerts = new HashSet<string>();   // avvisi già dati (chiave + ora di inizio)
        private const int HistoryLimit = 50;
        private string _image;                // campo "image" della stazione (logo scelto nel file)
        private string _officialCover;        // copertina mandata dalla radio per il prossimo titolo (RDS, GEDI)
        private string _trackCover;           // copertina ufficiale del brano in onda
        private CancellationTokenSource _imageCts;
        private NowPlayingWindow _nowPlaying;
        private HotKeys _hotKeys;
        private readonly System.Windows.Forms.Timer _clock = new System.Windows.Forms.Timer { Interval = 1000 };
        private DateTime? _sleepAt;           // timer di spegnimento
        private bool _sleepFading;
        private int _fadeTarget = -1;         // volume crescente della sveglia: volume da raggiungere
        private DateTime _lastAlarmCheck;
        // sincronizzazione delle stazioni con GitHub
        private bool _syncing, _quietReload;
        private DateTime _nextSync = DateTime.Now.AddSeconds(15);   // la prima poco dopo l'avvio, poi ogni 5 minuti
        private int _skinMonth;
        private bool _pausedByLock;           // spenta perché il PC è stato bloccato: si riaccende allo sblocco
        private string _balloonUrl;           // notifica di nuova versione: un clic apre la pagina per scaricarla
        private UpdateCheck.Release _balloonRelease;   // notifica di nuova versione: un clic la installa
        private bool _installing;
        private UpdateCheck.Release _availableRelease;   // versione nuova trovata: pulsante "Aggiorna" della finestra In riproduzione
        private bool _launchUpdateCheckDone;              // il primo controllo dopo l'avvio si fa sempre (le notifiche restano una al giorno)
        private bool _checkingUpdates;
        private ShowsWindow _showsWindow;
        private string _serviceNext;          // programma successivo dal servizio della radio (Rai)
        private DateTime _serviceNextStart;
        private string _nextText;             // "A seguire alle 20:00: …" per il programma in onda
        private string _serviceProgram;       // programma in onda dal servizio della radio (Rai, Radio Italia), se c'è
        private string _serviceCover;         // la sua immagine (indirizzo)
        private Show _currentShow;            // programma in onda (palinsesto personale o già pronto), se non c'è un brano
        private static List<Shows.Radio> BuiltInSchedules = LoadBuiltInSchedules();
        private DateTime _nextSchedulesCheck = DateTime.Now.AddMinutes(2);   // palinsesti da GitHub: poco dopo l'avvio, poi ogni giorno               // mese della skin applicata: a mezzanotte del primo si cambia

        public TrayApp()
        {
            if (!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            _ui = SynchronizationContext.Current;

            AppPaths.Ensure();
            _settings = Settings.Load();
            _player = new Player(_ui) { Volume = _settings.Volume };
            _player.StateChanged += OnStateChanged;
            _player.TitleReceived += OnTitle;
            _player.StationNameReceived += OnStationName;
            _player.Failed += message => Notify("Errore", (_station != null ? _station + ": " : "") + message, ToolTipIcon.Warning, force: true);
            _player.Notice += message => Notify(_station ?? "RadioTray", message, ToolTipIcon.Info);
            _player.Finished += () =>
            {
                if (_episode != null && _episode.Id != null) { PodcastEpisodeFinished(); return; }
                if (_episode != null) { _episodePositions.Set(_episode.Url, 0, 0); _episodeStart = 0; SaveEpisodePosition(true); }
                Notify("Puntata finita", _station ?? "", ToolTipIcon.Info);
            };
            _onAir = new OnAirPoller(_ui);
            _onAir.Song += OnAirSong;
            _onAir.Program += OnAirProgram;
            _onAir.NextProgram += (next, start) => { _serviceNext = next; _serviceNextStart = start; };
            _onAir.ProgramPath += path => _raiProgramPath = path;
            _player.CoverReceived += cover => _officialCover = cover;

            _menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
            _menu.Opening += (s, e) => { BuildMenu(); e.Cancel = false; };
            _menu.Closed += (s, e) => _settings.Save();
            _icon = new NotifyIcon { Icon = Icons.Off, Text = "RadioTray", ContextMenuStrip = _menu, Visible = true };
            _icon.MouseUp += OnIconClick;
            _icon.BalloonTipClicked += (s, e) => OnBalloonClicked();
            LoadTracks();

            _reloadTimer.Tick += (s, e) =>
            {
                _reloadTimer.Stop();
                LoadBookmarks(!_quietReload);
                _quietReload = false;
                // stazioni cambiate qui: si mandano subito su GitHub
                if (SyncEnabled && !_syncing && StationSync.LocalChanged()) _nextSync = DateTime.Now.AddSeconds(3);
            };
            LoadBookmarks(false);
            WatchBookmarks();
            RestoreLastStation();
            BuildMenu();
            UpdateTooltip();

            if (_settings.PlayOnStart && _url != null) Play();
            Startup.Refresh();
            if (_settings.HotKeys) RegisterHotKeys(false);
            if (_settings.NowPlayingVisible) ShowNowPlaying();
            _clock.Tick += (s, e) => Tick();
            _clock.Start();
            _player.OutputDevice = OutputDeviceNumber(_settings.OutputDevice);
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
            // avviso di nuova versione: un minuto dopo l'avvio, poi una volta al giorno (dal timer)
            var firstCheck = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
            firstCheck.Tick += (s, e) => { firstCheck.Stop(); firstCheck.Dispose(); CheckForUpdates(false); LoadPodcasts(); LoadSeries(); };
            firstCheck.Start();
            if (Program.JustUpdated)
            {
                var updated = new System.Windows.Forms.Timer { Interval = 2000 };
                updated.Tick += (s, e) =>
                {
                    updated.Stop(); updated.Dispose();
                    Notify("RadioTray è stato aggiornato", $"Ora hai la versione {Application.ProductVersion.Split('+')[0]}.", ToolTipIcon.Info, force: true);
                };
                updated.Start();
            }
            Task.Run(() => Log.Write($"Proxy per Internet: {Net.ProxyFor(new Uri("https://ice1.somafm.com/")) ?? "nessuno (connessione diretta)"}"));
        }

        #region Stazioni

        private void EnsureBookmarksFile()
        {
            if (File.Exists(AppPaths.Bookmarks)) return;
            using (var s = typeof(TrayApp).Assembly.GetManifestResourceStream("bookmarks.json"))
            using (var f = File.Create(AppPaths.Bookmarks))
                s.CopyTo(f);
            Log.Write("Creato " + AppPaths.Bookmarks + " con le stazioni predefinite");
        }

        private void LoadBookmarks(bool announce)
        {
            try
            {
                EnsureBookmarksFile();
            }
            catch (Exception e)
            {
                Log.Write("Impossibile creare il file delle stazioni: " + e.Message);
            }
            var b = Bookmarks.FromFile(AppPaths.Bookmarks, out string error);
            if (b == null)
            {
                Log.Write("Stazioni non caricate: " + error);
                Notify("Errore nel file delle stazioni", error, ToolTipIcon.Warning, force: true);
                return;
            }
            _bookmarks = b;
            Log.Write($"Caricate {b.StationCount} stazioni in {b.Groups.Count} gruppi");
            if (announce) Notify("Stazioni ricaricate", $"{b.StationCount} stazioni", ToolTipIcon.Info);
            // se la stazione attuale è cambiata nel file (per esempio l'indirizzo), la si aggiorna
            if (!_openedUrl && _station != null)
            {
                var st = _bookmarks.StationNamed(_station, _group);
                if (st != null) SetStation(_group, st);
            }
        }

        private void WatchBookmarks()
        {
            try
            {
                _watcher = new FileSystemWatcher(AppPaths.Folder, "bookmarks.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                };
                FileSystemEventHandler changed = (s, e) => _ui.Post(_ => { _reloadTimer.Stop(); _reloadTimer.Start(); }, null);
                _watcher.Changed += changed;
                _watcher.Created += changed;
                _watcher.Renamed += (s, e) => changed(s, e);
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                Log.Write("Impossibile sorvegliare il file delle stazioni: " + e.Message);
            }
        }

        private void RestoreLastStation()
        {
            var st = _settings.LastGroup != null && _settings.LastStation != null
                ? _bookmarks.StationNamed(_settings.LastStation, _settings.LastGroup) : null;
            if (st != null)
            {
                SetStation(_settings.LastGroup, st);
            }
            else
            {
                var first = _bookmarks.Groups.SelectMany(g => g.Stations.Select(s => (g, s))).FirstOrDefault();
                if (first.s != null) SetStation(first.g.Name, first.s);
            }
        }

        private void SetStation(string group, Station st)
        {
            _group = group;
            _station = st.Name;
            _url = st.Url;
            _direct = st.Direct;
            _notifications = st.Notifications;
            _mirrors = st.Mirrors.ToList();
            _image = st.Image;
            _openedUrl = false;
            _episode = null;
        }

        private IEnumerable<(Group group, Station station)> AllStations() =>
            _bookmarks.Groups.Where(g => !g.IsRoot).Concat(_bookmarks.Groups.Where(g => g.IsRoot))
                .SelectMany(g => g.Stations.Select(s => (g, s)));

        private void PlayStation(string group, Station st)
        {
            SetStation(group, st);
            _settings.LastGroup = group;
            _settings.LastStation = st.Name;
            _settings.Save();
            Play();
        }

        private void Play()
        {
            if (_url == null) return;
            _track = TrackInfo.Create(null, null);
            _officialCover = null;
            _trackCover = null;
            _currentShow = null;
            Log.Write($"Accendo «{_station}» ({_url})");
            ApplyStationVolume();
            _pausedByLock = false;
            _player.Play(_url, _direct, _mirrors, finite: _episode != null, startSeconds: _episode != null ? _episodeStart : 0);
            _serviceProgram = null;
            _serviceCover = null;
            _serviceNext = null;
            _raiProgramPath = null;
            if (_episode == null) _onAir.StartFor(_url); else _onAir.Stop();
            UpdateTooltip();
        }

        private void Stop()
        {
            Log.Write("Spengo");
            _pausedByLock = false;
            _player.Stop();
            _track = TrackInfo.Create(null, null);
            UpdateTooltip();
        }

        private void TogglePlay()
        {
            if (_player.State == PlayerState.Stopped) Play();
            else if (_episode != null) PauseEpisode();
            else Stop();
        }

        /// <summary>Puntata: pausa vera (si riparte da questo punto).</summary>
        private void PauseEpisode()
        {
            if (_player.State == PlayerState.Playing) _episodeStart = _player.Position;
            SaveEpisodePosition(true, true);   // in pausa: la posizione arriva presto anche sul sito
            Log.Write("Puntata in pausa a " + Podcasts.Clock(_episodeStart));
            _player.Stop();
            UpdateTooltip();
            UpdateNowPlaying();
        }

        /// <summary>Puntata: avanti o indietro di qualche secondo (si riparte da lì).</summary>
        private void SeekEpisode(double delta)
        {
            if (_episode == null) return;
            double now = _player.State == PlayerState.Playing ? _player.Position : _episodeStart;
            double max = _player.Duration > 0 ? _player.Duration - 5 : double.MaxValue;
            _episodeStart = Math.Max(0, Math.Min(max, now + delta));
            Log.Write($"Puntata: {(delta > 0 ? "avanti" : "indietro")} di {Math.Abs(delta)} s → {Podcasts.Clock(_episodeStart)}");
            if (_player.State != PlayerState.Stopped) Play();
            else UpdateNowPlaying();
        }

        /// <summary>Barra della puntata: si riparte da quel punto (anche in pausa).</summary>
        private void SeekEpisodeTo(double seconds)
        {
            if (_episode == null) return;
            double now = _player.State == PlayerState.Playing ? _player.Position : _episodeStart;
            SeekEpisode(seconds - now);
            SaveEpisodePosition(true, _player.State == PlayerState.Stopped);
        }

        private void SaveEpisodePosition(bool force) => SaveEpisodePosition(force, false);

        /// <param name="important">la posizione va subito anche sul sito (in pausa)</param>
        private void SaveEpisodePosition(bool force, bool important)
        {
            if (_episode == null || (!force && (DateTime.UtcNow - _lastPositionSave).TotalSeconds < 10)) return;
            _lastPositionSave = DateTime.UtcNow;
            double pos = _player.State == PlayerState.Playing ? _player.Position : _episodeStart;
            if (_episode.Id != null)
            {
                // podcast: la posizione va nello stato condiviso con il sito
                _podcastState.SetPosition(_episode.Id, pos, _player.Duration > 0 ? _player.Duration : _episode.Duration, PodcastState.Now());
                SavePodcastState(important);
                return;
            }
            _episodePositions.Set(_episode.Url, pos, _player.Duration > 0 ? _player.Duration : _episode.Duration);
            try { Ui.WriteText(EpisodePositionsPath, _episodePositions.ToJson()); }
            catch (Exception e) { Log.Write("Posizione della puntata non salvata: " + e.Message); }
        }

        /// <summary>"12:34 / 1:35:29" della puntata in ascolto.</summary>
        private string EpisodeClock()
        {
            double pos = _player.State == PlayerState.Playing ? _player.Position : _episodeStart;
            double dur = _player.Duration > 0 ? _player.Duration : _episode?.Duration ?? 0;
            return Podcasts.Clock(pos) + (dur > 0 ? " / " + Podcasts.Clock(dur) : "");
        }

        private void Step(int delta)
        {
            var all = AllStations().ToList();
            if (all.Count == 0) return;
            int index = all.FindIndex(x => x.group.Name == _group && x.station.Name == _station);
            index = index < 0 ? 0 : (index + delta + all.Count) % all.Count;
            PlayStation(all[index].group.Name, all[index].station);
        }

        private void OpenUrl()
        {
            string url = InputDialog.Ask("Apri indirizzo", "Indirizzo di una radio o di una playlist (.pls, .m3u…):", _settings.LastOpenedUrl);
            if (string.IsNullOrEmpty(url)) return;
            if (!url.Contains("://")) url = "http://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                Notify("Errore", "Indirizzo non valido", ToolTipIcon.Warning, force: true);
                return;
            }
            _settings.LastOpenedUrl = url;
            _group = null;
            _station = uri.Host;
            _url = url;
            _direct = false;
            _notifications = true;
            _mirrors = new List<string>();
            _openedUrl = true;
            Play();
        }

        #endregion

        #region Lettore

        private void OnStateChanged(PlayerState state)
        {
            _icon.Icon = state == PlayerState.Stopped ? Icons.Off : Icons.On;
            if (state == PlayerState.Stopped)
            {
                _track = TrackInfo.Create(null, null);
                _onAir.Stop();
                _serviceProgram = null;
                _serviceCover = null;
                _serviceNext = null;
                if (_sleepAt != null) CancelSleep(false);
                _fadeTarget = -1;
            }
            UpdateTooltip();
            RefreshImage();
        }

        private void OnStationName(string name)
        {
            // solo per gli indirizzi aperti a mano: le stazioni dell'elenco tengono il loro nome
            if (_openedUrl && !string.IsNullOrEmpty(name)) { _station = name; UpdateTooltip(); }
        }

        private void OnTitle(string raw)
        {
            var info = TrackInfo.FromStreamTitle(raw);
            if (StationIn(_settings.SwappedStations)) info = info.Swapped();   // stazione che scrive "Titolo - Artista"
            if (StationIn(_settings.IgnoredTitleStations) || info.IsFillerForStation(_station))
            {
                // jingle o pubblicità: la radio manda solo il proprio nome
                if (!_track.IsEmpty) { _track = TrackInfo.Create(null, null); UpdateTooltip(); RefreshImage(); }
                return;
            }
            if (info.IsEmpty || info.SameAs(_track)) return;
            _track = info;
            Log.Write($"Brano: {raw}");
            UpdateTooltip();
            NewTrack(info);
        }

        /// <summary>Brano dal servizio "in onda" (Deejay, Capital, m2o); senza artista è il nome del programma.</summary>
        private void OnAirSong(string title, string artist, string cover)
        {
            if (artist.Length > 0) _officialCover = cover;
            if (_player.State == PlayerState.Stopped || StationIn(_settings.IgnoredTitleStations)) return;
            var info = TrackInfo.Create(title, artist);
            if (StationIn(_settings.SwappedStations)) info = info.Swapped();
            if (info.IsEmpty || info.SameAs(_track)) return;
            _track = info;
            Log.Write($"Brano (servizio): {artist} - {title}");
            UpdateTooltip();
            if (artist.Length > 0) NewTrack(info);
        }

        /// <summary>Programma Rai in onda (dal palinsesto di RaiPlay Sound): si mostra come quello del palinsesto già pronto.</summary>
        private void OnAirProgram(string program, string cover)
        {
            if (_player.State == PlayerState.Stopped) return;
            if (program != null && !_track.IsEmpty)
            {
                // finito il brano, va in onda un programma
                _track = TrackInfo.Create(null, null);
                _officialCover = null;
                _trackCover = null;
                UpdateTooltip();
            }
            if (program != _serviceProgram && program != null) Log.Write($"Programma (servizio): {program}");
            _serviceProgram = program;
            _serviceCover = program == null ? null : cover;
            UpdateCurrentShow(DateTime.Now);
            RefreshImage();
        }

        /// <summary>Chiave della stazione attuale per le impostazioni per stazione.</summary>
        private string StationKey => _station == null ? null : _openedUrl ? "url\n" + _url : _group + "\n" + _station;

        private bool StationIn(List<string> list) => StationKey != null && list.Contains(StationKey);

        private void ToggleStation(List<string> list)
        {
            string key = StationKey;
            if (key == null) return;
            if (!list.Remove(key)) list.Add(key);
            _settings.Save();
        }

        #endregion

        #region Icona, notifiche e menu

        private void Notify(string title, string text, ToolTipIcon icon, bool force = false)
        {
            if (!force && !_settings.Notifications) return;
            _balloonTrack = null;
            _balloonUrl = null;
            _balloonRelease = null;
            _balloonListen = null;
            _icon.ShowBalloonTip(5000, TrackInfo.Truncate(title, 63), TrackInfo.Truncate(string.IsNullOrEmpty(text) ? " " : text, 250), icon);
        }

        private void UpdateTooltip()
        {
            string text;
            switch (_player.State)
            {
                case PlayerState.Connecting:
                    text = $"Connessione a {_station}…";
                    break;
                case PlayerState.Playing:
                    text = !_track.IsEmpty ? _station + "\n" + _track.Title + (_track.Artist.Length > 0 ? " - " + _track.Artist : "")
                         : _currentShow != null ? _station + "\n" + _currentShow.Name : _station;
                    break;
                default:
                    text = "RadioTray (spenta)";
                    break;
            }
            // NotifyIcon accetta al massimo 63 caratteri
            _icon.Text = TrackInfo.Truncate(text ?? "RadioTray", 63);
            UpdateNowPlaying();
        }

        private void OnIconClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) ShowMenu();
            else if (e.Button == MouseButtons.Middle) TogglePlay();
        }

        /// <summary>Apre il menu anche con il tasto sinistro (NotifyIcon lo fa da sé solo con il destro).</summary>
        private void ShowMenu()
        {
            var show = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
            show?.Invoke(_icon, null);
        }

        private ToolStripMenuItem Item(string text, Action action, bool enabled = true)
        {
            var item = new ToolStripMenuItem(text) { Enabled = enabled };
            if (action != null) item.Click += (s, e) => action();
            return item;
        }

        private static string Truncate(string s) => TrackInfo.Truncate(s, MenuLineLength);

        /// <summary>Nei menu "&amp;" introduce una scorciatoia: si raddoppia per mostrarlo.</summary>
        private static string Escape(string s) => (s ?? "").Replace("&", "&&");

        private void BuildMenu()
        {
            _menu.SuspendLayout();
            foreach (ToolStripItem old in _menu.Items.Cast<ToolStripItem>().ToList()) old.Dispose();
            _menu.Items.Clear();
            var bold = new Font(_menu.Font, FontStyle.Bold);
            var state = _player.State;

            // brano in onda: clic per copiarlo
            if (state == PlayerState.Playing && !_track.IsEmpty)
            {
                bool favorite = _favorites.Find(_track.Title, _track.Artist) != null;
                var title = new ToolStripMenuItem((favorite ? "★ " : "♪ ") + Escape(Truncate(_track.Title.Length > 0 ? _track.Title : _track.Artist)));
                FillTrackMenu(title, favorite);
                _menu.Items.Add(title);
                if (_track.Title.Length > 0 && _track.Artist.Length > 0)
                {
                    var artistItem = new ToolStripMenuItem("    " + Escape(Truncate(_track.Artist)));
                    FillTrackMenu(artistItem, favorite);
                    _menu.Items.Add(artistItem);
                }
                _menu.Items.Add(new ToolStripSeparator());
            }

            if (state == PlayerState.Playing && _track.IsEmpty && _currentShow != null)
            {
                _menu.Items.Add(Item("🎙 " + Escape(Truncate(_currentShow.Name)), ShowShows));
                _menu.Items.Add(Item("    " + Escape(Truncate(_currentShow.Subtitle)), ShowShows));
                string times = Shows.DescribeTimes(_currentShow, DateTime.Now);
                if (times != null) _menu.Items.Add(Item("    " + times, ShowShows));
                if (_nextText != null) _menu.Items.Add(Item("    " + Escape(TrackInfo.Truncate(_nextText, 60)), ShowShows));
                if (!_currentShow.FromService)
                {
                    var show = _currentShow;
                    bool followed = _settings.FollowedShows.Contains(Shows.FollowKey(show));
                    _menu.Items.Add(Item(followed ? "    ★ Programma seguito (clic: non seguire più)" : "    ☆ Segui questo programma", () => ToggleFollow(show)));
                    var replay = EpisodesMenu(show, "    ⟲ Riascolta le ultime puntate");
                    if (replay != null) _menu.Items.Add(replay);
                }
                else if (_raiProgramPath != null)
                {
                    _menu.Items.Add(RaiEpisodesMenu(_currentShow, _raiProgramPath, "    ⟲ Riascolta le ultime puntate"));
                }
                _menu.Items.Add(new ToolStripSeparator());
            }

            string name = Escape(TrackInfo.Truncate(_station ?? "", 40));
            ToolStripMenuItem toggle;
            if (_episode != null)
            {
                toggle = Item(state == PlayerState.Stopped ? $"▶ Riprendi «{name}» da {Podcasts.Clock(_episodeStart)}" : $"⏸ Pausa «{name}» ({EpisodeClock()})", TogglePlay);
                toggle.Font = bold;
                _menu.Items.Add(toggle);
                _menu.Items.Add(Item("⏪ Indietro di 30 secondi", () => SeekEpisode(-30)));
                _menu.Items.Add(Item("⏩ Avanti di 30 secondi", () => SeekEpisode(+30)));
                if (_episode.Id != null)
                {
                    string id = _episode.Id;
                    _menu.Items.Add(Item(_podcastState.InQueue(id) ? "✓ In coda (clic: togli)" : "+ Aggiungi alla coda", () => { _podcastState.ToggleQueue(id, PodcastState.Now()); SavePodcastState(true); }));
                    _menu.Items.Add(Item("✓ Segna come ascoltata", () => { _podcastState.MarkDone(id, PodcastState.Now()); SavePodcastState(true); }));
                    if (_episode.Link != null) { string link = _episode.Link; _menu.Items.Add(Item("Pagina della puntata", () => Ui.OpenInBrowser(link))); }
                }
                _menu.Items.Add(Item("Chiudi la puntata", () => { SaveEpisodePosition(true); Stop(); _episode = null; _episodeStart = 0; UpdateTooltip(); UpdateNowPlaying(); }));
            }
            else
            {
                if (state == PlayerState.Stopped)
                    toggle = Item(_station != null ? $"Accendi «{name}»" : "Accendi", Play, _url != null);
                else
                    toggle = Item($"Spegni «{name}»", Stop);
                toggle.Font = bold;
                _menu.Items.Add(toggle);
            }
            if (state == PlayerState.Connecting)
                _menu.Items.Add(Item("    Connessione…", null, false));
            else if (state == PlayerState.Playing && _player.Format != null)
                _menu.Items.Add(Item("    " + _player.Format, null, false));
            string fmLine = FmText(true);
            if (fmLine != null) _menu.Items.Add(Item("    " + fmLine, null, false));
            if (state == PlayerState.Playing && _episode == null)
            {
                var swapped = Item("Titolo e artista al contrario per questa stazione", () =>
                {
                    ToggleStation(_settings.SwappedStations);
                    _track = _track.Swapped();
                    UpdateTooltip();
                });
                swapped.Checked = StationIn(_settings.SwappedStations);
                swapped.ToolTipText = "Per le radio che scrivono \"Titolo - Artista\" invece di \"Artista - Titolo\"";
                var ignore = Item("Ignora i titoli di questa stazione", () =>
                {
                    ToggleStation(_settings.IgnoredTitleStations);
                    if (StationIn(_settings.IgnoredTitleStations)) { _track = TrackInfo.Create(null, null); UpdateTooltip(); }
                });
                ignore.Checked = StationIn(_settings.IgnoredTitleStations);
                ignore.ToolTipText = "Per le radio che mandano titoli sbagliati o vecchi";
                var perStation = new ToolStripMenuItem("Titoli di questa stazione");
                perStation.DropDownItems.Add(swapped);
                perStation.DropDownItems.Add(ignore);
                _menu.Items.Add(perStation);
            }
            if (_url != null && _station != null && _episode == null)   // durante una puntata non serve
                _menu.Items.Add(Item($"Apri il sito di «{name}»", OpenStationSite));

            AddVolume();
            _menu.Items.Add(OutputMenu());
            _menu.Items.Add(new ToolStripSeparator());

            // stazioni: i gruppi come sottomenu, poi le stazioni del gruppo "root"
            foreach (var g in _bookmarks.Groups.Where(g => !g.IsRoot))
            {
                var sub = new ToolStripMenuItem(Escape(g.Name));
                foreach (var st in g.Stations) sub.DropDownItems.Add(StationItem(g, st));
                if (g.Stations.Count == 0) sub.DropDownItems.Add(Item("(nessuna stazione)", null, false));
                if (!_openedUrl && g.Name == _group && state != PlayerState.Stopped) sub.Font = bold;
                _menu.Items.Add(sub);
            }
            foreach (var g in _bookmarks.Groups.Where(g => g.IsRoot))
                foreach (var st in g.Stations) _menu.Items.Add(StationItem(g, st));
            if (_bookmarks.StationCount == 0)
                _menu.Items.Add(Item("Nessuna stazione: Preferenze → Modifica stazioni…", null, false));

            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item("Stazione precedente", () => Step(-1), _bookmarks.StationCount > 0));
            _menu.Items.Add(Item("Stazione successiva", () => Step(+1), _bookmarks.StationCount > 0));
            _menu.Items.Add(HistoryMenu());
            _menu.Items.Add(Item("Brani preferiti…", ShowFavorites));
            _menu.Items.Add(PodcastsMenu());
            _menu.Items.Add(SeriesMenu());
            var np = Item("Finestra In riproduzione", ToggleNowPlaying);
            np.Checked = _nowPlaying != null && !_nowPlaying.IsDisposed && _nowPlaying.Visible;
            _menu.Items.Add(np);
            _menu.Items.Add(SleepMenu());
            string alarm = _settings.AlarmEnabled ? $"Radiosveglia: {Alarm.DescribeMinutes(_settings.AlarmMinutes)} {Alarm.DescribeDays(_settings.AlarmDays)}…" : "Radiosveglia…";
            var alarmItem = Item(alarm, ConfigureAlarm);
            alarmItem.Checked = _settings.AlarmEnabled;
            _menu.Items.Add(alarmItem);
            var todayMenu = TodayMenu();
            if (todayMenu != null) _menu.Items.Add(todayMenu);
            _menu.Items.Add(FollowedMenu());
            var site = Item("Palinsesti di tutte le radio (sito)", () => Ui.OpenInBrowser(Shows.SiteUrl));
            site.ToolTipText = "Cosa va in onda adesso su tutte le radio, il palinsesto del giorno e le frequenze FM, nel browser";
            _menu.Items.Add(site);
            _menu.Items.Add(Item("Palinsesto personale…", ShowShows));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item("Cerca stazioni…", ShowSearch));
            _menu.Items.Add(Item("Apri indirizzo…", OpenUrl));
            if (_openedUrl && _episode == null && _url != null)
                _menu.Items.Add(Item($"Aggiungi «{Escape(TrackInfo.Truncate(_station, 30))}» alle stazioni…", () => AddToStations(_station, _url)));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(PreferencesMenu());
            _menu.Items.Add(Item("Informazioni su RadioTray", About));
            _menu.Items.Add(Item("Esci", Quit));
            _menu.ResumeLayout();
        }

        private ToolStripMenuItem StationItem(Group g, Station st)
        {
            var item = Item(Escape(Truncate(st.Name)), () => PlayStation(g.Name, st));
            item.Checked = !_openedUrl && g.Name == _group && st.Name == _station && _player.State != PlayerState.Stopped;
            return item;
        }

        private void AddVolume()
        {
            var label = new ToolStripLabel($"Volume {_player.Volume}%") { Margin = new Padding(20, 2, 0, 0) };
            var bar = new TrackBar
            {
                Minimum = 0,
                Maximum = 100,
                TickFrequency = 10,
                SmallChange = 5,
                LargeChange = 10,
                Value = _player.Volume,
                AutoSize = false,
                Width = 180,
                Height = 28,
                TickStyle = TickStyle.None,
                BackColor = SystemColors.Menu,
            };
            bar.ValueChanged += (s, e) =>
            {
                SetVolume(bar.Value, false);
                label.Text = $"Volume {bar.Value}%";
            };
            _menu.Items.Add(label);
            _menu.Items.Add(new ToolStripControlHost(bar) { Margin = new Padding(14, 0, 4, 2), AutoSize = false, Width = 190, Height = 30 });
        }

        private ToolStripMenuItem PreferencesMenu()
        {
            var prefs = new ToolStripMenuItem("Preferenze");
            prefs.DropDownItems.Add(Item("Modifica stazioni…", ShowStationEditor));
            prefs.DropDownItems.Add(Item("Ricarica stazioni", () => LoadBookmarks(true)));
            prefs.DropDownItems.Add(Item("Apri la cartella di RadioTray", () => OpenFolder(AppPaths.Folder)));
            prefs.DropDownItems.Add(SkinMenu());
            var volumes = Item("Ricorda il volume di ogni stazione", () => { _settings.StationVolumesEnabled = !_settings.StationVolumesEnabled; _settings.Save(); });
            volumes.Checked = _settings.StationVolumesEnabled;
            volumes.ToolTipText = "Le radio non hanno tutte lo stesso volume: quello che scegli per una stazione torna ogni volta che la ascolti";
            prefs.DropDownItems.Add(volumes);
            var alertMenu = new ToolStripMenuItem("Avviso dei programmi seguiti");
            foreach (int m in new[] { 0, 5, 10, 15 })
            {
                int minutes = m;
                var it = Item(minutes == 0 ? "All'inizio" : $"{minutes} minuti prima", () => { _settings.ShowAlertMinutes = minutes; _settings.Save(); });
                it.Checked = _settings.ShowAlertMinutes == minutes;
                alertMenu.DropDownItems.Add(it);
            }
            prefs.DropDownItems.Add(alertMenu);
            prefs.DropDownItems.Add(FmMenu());
            var pause = new ToolStripMenuItem("Pausa automatica");
            var onLock = Item("Spegni quando blocchi il PC (Win+L)", () => { _settings.PauseOnLock = !_settings.PauseOnLock; _settings.Save(); });
            onLock.Checked = _settings.PauseOnLock;
            var resume = Item("Riaccendi quando lo sblocchi", () => { _settings.ResumeAfterUnlock = !_settings.ResumeAfterUnlock; _settings.Save(); }, _settings.PauseOnLock);
            resume.Checked = _settings.ResumeAfterUnlock;
            pause.DropDownItems.Add(onLock);
            pause.DropDownItems.Add(resume);
            prefs.DropDownItems.Add(pause);
            var updates = Item("Avvisami quando c'è una nuova versione", () => { _settings.CheckUpdates = !_settings.CheckUpdates; _settings.Save(); });
            updates.Checked = _settings.CheckUpdates;
            prefs.DropDownItems.Add(updates);
            var install = Item("Installa gli aggiornamenti dall'app", () => { _settings.InstallUpdates = !_settings.InstallUpdates; _settings.Save(); });
            install.Checked = _settings.InstallUpdates;
            prefs.DropDownItems.Add(install);
            prefs.DropDownItems.Add(Item(_installing ? "Aggiornamento in corso…" : _checkingUpdates ? "Controllo in corso…" : "Controlla gli aggiornamenti ora",
                                         () => CheckForUpdates(true), !_checkingUpdates && !_installing));
            prefs.DropDownItems.Add(SyncMenu());
            var backup = new ToolStripMenuItem("Backup");
            backup.DropDownItems.Add(Item("Esporta backup…", ExportBackup));
            backup.DropDownItems.Add(Item("Importa backup (anche dal Mac)…", ImportBackup));
            backup.DropDownItems.Add(new ToolStripSeparator());
            backup.DropDownItems.Add(Item("Esporta stazioni come playlist (.m3u, .pls)…", ExportPlaylist, _bookmarks.StationCount > 0 || _url != null));
            prefs.DropDownItems.Add(backup);
            prefs.DropDownItems.Add(new ToolStripSeparator());
            var notifications = Item("Notifiche dei brani", () => { _settings.Notifications = !_settings.Notifications; _settings.Save(); });
            notifications.Checked = _settings.Notifications;
            prefs.DropDownItems.Add(notifications);
            var playOnStart = Item("Accendi l'ultima stazione all'avvio", () => { _settings.PlayOnStart = !_settings.PlayOnStart; _settings.Save(); });
            playOnStart.Checked = _settings.PlayOnStart;
            prefs.DropDownItems.Add(playOnStart);
            var startup = Item("Avvia RadioTray con Windows", () =>
            {
                string err = Startup.Set(!Startup.IsEnabled);
                if (err != null) MessageBox.Show("Impossibile cambiare l'avvio con Windows:\n" + err, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
            startup.Checked = Startup.IsEnabled;
            prefs.DropDownItems.Add(startup);
            var keys = Item("Scorciatoie da tastiera (Ctrl+Alt e tasti multimediali)", () =>
            {
                _settings.HotKeys = !_settings.HotKeys;
                _settings.Save();
                if (_settings.HotKeys) RegisterHotKeys(true);
                else _hotKeys?.Unregister();
            });
            keys.Checked = _settings.HotKeys;
            prefs.DropDownItems.Add(keys);
            var keyList = new ToolStripMenuItem("Elenco delle scorciatoie");
            foreach (var k in HotKeys.All) keyList.DropDownItems.Add(Item(k.text, null, false));
            prefs.DropDownItems.Add(keyList);
            prefs.DropDownItems.Add(new ToolStripSeparator());
            prefs.DropDownItems.Add(Item(_diagnosing ? "Diagnostica di rete (in corso…)" : "Diagnostica di rete…", Diagnose, !_diagnosing));
            prefs.DropDownItems.Add(Item("Apri il registro", ShowLog));
            return prefs;
        }

        #region Preferiti e cronologia

        private void LoadTracks()
        {
            _favorites = FavoriteTracks.FromFile(AppPaths.Favorites, out string e1) ?? new FavoriteTracks();
            if (e1 != null) Log.Write("Brani preferiti non leggibili: " + e1);
            _history = FavoriteTracks.FromFile(AppPaths.History, out string e2) ?? new FavoriteTracks();
            if (e2 != null) Log.Write("Ascoltati di recente non leggibili: " + e2);
        }

        private void SaveFavorites()
        {
            try { Ui.WriteText(AppPaths.Favorites, _favorites.ToJson()); }
            catch (Exception e) { Log.Write("Impossibile salvare i brani preferiti: " + e.Message); }
            // con la sincronizzazione attiva, il brano arriva presto anche sul sito e sugli altri computer
            if (SyncEnabled && _nextSync > DateTime.Now.AddSeconds(30)) _nextSync = DateTime.Now.AddSeconds(30);
            if (_favoritesWindow != null && !_favoritesWindow.IsDisposed) _favoritesWindow.Refill();
        }

        private void SaveHistory()
        {
            try { Ui.WriteText(AppPaths.History, _history.ToJson()); }
            catch (Exception e) { Log.Write("Impossibile salvare gli ascoltati di recente: " + e.Message); }
        }

        /// <summary>Brano nuovo: cronologia e notifica (un clic sulla notifica lo aggiunge ai preferiti).</summary>
        private void NewTrack(TrackInfo info)
        {
            if (_history.Record(info.Title, info.Artist, _station ?? "", DateTime.UtcNow, HistoryLimit)) SaveHistory();
            _trackCover = _officialCover;
            _officialCover = null;
            RefreshImage();
            if (!_notifications || !_settings.Notifications) return;
            bool favorite = _favorites.Find(info.Title, info.Artist) != null;
            Notify((favorite ? "★ " : "") + (_station ?? "RadioTray"), info.Text + (favorite ? "" : "\n(clic qui: ★ aggiungi ai preferiti)"), ToolTipIcon.None);
            _balloonTrack = favorite ? null : info;
        }

        private void OnBalloonClicked()
        {
            var t = _balloonTrack;
            string url = _balloonUrl;
            var release = _balloonRelease;
            var listen = _balloonListen;
            _balloonTrack = null;
            _balloonUrl = null;
            _balloonRelease = null;
            _balloonListen = null;
            if (listen != null) listen();
            else if (release != null) OfferUpdate(release);
            else if (url != null) Ui.OpenInBrowser(url);
            else if (t != null) AddFavorite(t.Title, t.Artist, _station);
            else ShowMenu();
        }

        private void AddFavorite(string title, string artist, string station)
        {
            var t = _favorites.Add(title, artist, station ?? "", DateTime.UtcNow, out bool present);
            if (!present) SaveFavorites();
            Notify(present ? "★ Già nei brani preferiti" : "★ Aggiunto ai brani preferiti", t.DisplayText, ToolTipIcon.Info, force: true);
        }

        private void FillTrackMenu(ToolStripMenuItem parent, bool favorite)
        {
            var track = _track;
            parent.DropDownItems.Add(favorite ? Item("★ Già nei brani preferiti", null, false)
                                              : Item("★ Aggiungi ai brani preferiti", () => AddFavorite(track.Title, track.Artist, _station)));
            parent.DropDownItems.Add(Item("Copia titolo e artista", CopyTrack));
            parent.DropDownItems.Add(Item("Cerca su YouTube", () =>
                Ui.OpenInBrowser(FavoriteTracks.SearchUrl(new FavoriteTrack { Title = track.Title, Artist = track.Artist }, TrackSearchSite.YouTube))));
            parent.DropDownItems.Add(new ToolStripSeparator());
            parent.DropDownItems.Add(Item("Brani preferiti…", ShowFavorites));
        }

        private ToolStripMenuItem HistoryMenu()
        {
            var menu = new ToolStripMenuItem("Ascoltati di recente");
            var recent = _history.Tracks.Reverse().Take(20).ToList();
            if (recent.Count == 0) menu.DropDownItems.Add(Item("(ancora nessun brano)", null, false));
            foreach (var t in recent)
            {
                bool favorite = _favorites.Find(t.Title, t.Artist) != null;
                var item = Item((favorite ? "★ " : "") + Escape(Truncate(t.DisplayText)), () => AddFavorite(t.Title, t.Artist, t.Station));
                item.ToolTipText = $"{t.Station}, {t.Added.ToLocalTime():HH:mm} — clic: aggiungi ai preferiti";
                menu.DropDownItems.Add(item);
            }
            return menu;
        }

        private void ShowFavorites()
        {
            if (_favoritesWindow == null || _favoritesWindow.IsDisposed)
                _favoritesWindow = new FavoritesWindow(() => _favorites, tracks => { _favorites.Remove(tracks); SaveFavorites(); });
            Ui.Bring(_favoritesWindow);
        }

        #endregion

        #region Ricerca ed editor delle stazioni

        /// <summary>Ascolta un indirizzo che non è nell'elenco (ricerca, prova dall'editor).</summary>
        private void PlayUrl(string name, string url) => PlayUrl(name, url, null);

        private void PlayUrl(string name, string url, List<string> mirrors)
        {
            _group = null;
            _station = string.IsNullOrEmpty(name) ? new Uri(url).Host : name;
            _url = url;
            _direct = false;
            _notifications = true;
            _mirrors = mirrors ?? new List<string>();
            _image = null;
            _openedUrl = true;
            _episode = null;
            Play();
        }

        /// <summary>
        /// Trascina e ascolta: un file .pls / .m3u o un link lasciato sulla finestra In riproduzione parte subito;
        /// dal menu poi "Aggiungi … alle stazioni".
        /// </summary>
        private void PlayDropped(string[] files, string text)
        {
            string file = files?.FirstOrDefault();
            if (file != null)
            {
                if (!PlaylistParser.IsPlaylistFileName(file))
                {
                    Notify("Trascina e ascolta", "Si possono trascinare un link a una radio o un file .pls / .m3u", ToolTipIcon.Warning, force: true);
                    return;
                }
                List<PlaylistStation> stations;
                string problem;
                try { stations = PlaylistParser.StationsFromPlaylistData(File.ReadAllBytes(file), file, out problem); }
                catch (Exception e) { stations = null; problem = e.Message; }
                if (stations == null)
                {
                    Notify("Trascina e ascolta", problem, ToolTipIcon.Warning, force: true);
                    return;
                }
                Log.Write($"Trascinato {Path.GetFileName(file)}: {stations.Count} stazioni, ascolto «{stations[0].Name}»");
                PlayUrl(stations[0].Name, stations[0].Url, stations[0].Mirrors);
                return;
            }
            string link = PlaylistParser.LinkFromText(text);
            if (link == null)
            {
                Notify("Trascina e ascolta", "Nel testo trascinato non c'è un indirizzo web", ToolTipIcon.Warning, force: true);
                return;
            }
            Log.Write("Trascinato il link " + link);
            _settings.LastOpenedUrl = link;
            PlayUrl(null, link);
        }

        private void ShowSearch()
        {
            if (_searchWindow == null || _searchWindow.IsDisposed) _searchWindow = new SearchWindow(PlayUrl, s => AddToStations(s.Name, s.Url, s), _settings);
            Ui.Bring(_searchWindow);
        }

        private void ShowStationEditor()
        {
            if (_stationEditor != null && !_stationEditor.IsDisposed) { Ui.Bring(_stationEditor); return; }
            string text;
            try
            {
                EnsureBookmarksFile();
                text = File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8);
            }
            catch (Exception e)
            {
                MessageBox.Show("Impossibile leggere il file delle stazioni:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (BookmarksDocument.Parse(text, out string error) == null)
            {
                MessageBox.Show("Il file delle stazioni ha un errore e va corretto come testo:\n\n" + error, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                EditBookmarks();
                return;
            }
            // se mentre l'editor è aperto arriva una sincronizzazione, le novità si uniscono a quello che si salva
            _stationEditor = new StationEditor(text, edited => SaveBookmarks(BookmarksSync.MergeEdited(text, edited, CurrentBookmarks())), PlayUrl, EditBookmarks);
            Ui.Bring(_stationEditor);
        }

        /// <summary>Il file delle stazioni com'è adesso; null se manca o ha un errore.</summary>
        private static string CurrentBookmarks()
        {
            string now = ReadText(AppPaths.Bookmarks);
            return now != null && Bookmarks.Parse(now, out _) != null ? now : null;
        }

        /// <summary>Aggiunge una stazione all'elenco chiedendo nome e gruppo.</summary>
        private void AddToStations(string name, string url) => AddToStations(name, url, null);

        /// <summary>found: la stazione di Cerca stazioni, per proporre il gruppo dal nome, dal genere o dal paese.</summary>
        private void AddToStations(string name, string url, FoundStation found)
        {
            BookmarksDocument doc;
            try
            {
                EnsureBookmarksFile();
                doc = BookmarksDocument.Parse(File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8), out string error);
                if (doc == null) { MessageBox.Show("Il file delle stazioni ha un errore:\n" + error, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            }
            catch (Exception e)
            {
                MessageBox.Show("Impossibile leggere il file delle stazioni:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (doc.ContainsUrl(url) && MessageBox.Show($"Un'altra stazione ha già questo indirizzo:\n{url}\n\nAggiungerla lo stesso?", "RadioTray",
                                                         MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var groups = doc.Groups.Where(g => !g.IsRoot).Select(g => g.Name).ToList();
            string suggested = found != null ? RadioBrowser.SuggestGroup(found.Name, found.Tags, found.Country, groups) : null;
            groups.Add("(senza gruppo)");
            while (true)
            {
                var r = Ui.AskFields("Aggiungi alle stazioni", "Aggiungi", new[]
                {
                    ("Nome della stazione:", name, (string[])null),
                    ("Gruppo (scegli o scrivi un nome nuovo):", suggested ?? (_group != null && !_openedUrl ? _group : groups[0]), groups.ToArray()),
                });
                if (r == null) return;
                var group = r[1].Length == 0 || r[1] == "(senza gruppo)" ? doc.RootGroup() : doc.GroupNamed(r[1]);
                string error = group == null ? doc.AddGroup(r[1], out group) : null;
                BookmarksDocument.DocStation created = null;
                if (error == null) error = doc.AddStation(group, r[0], url, out created);
                if (error == null && found?.Homepage != null) doc.SetHomepage(created, found.Homepage);
                if (error == null) error = SaveBookmarks(doc.ToJson());
                if (error == null)
                {
                    Notify("Stazione aggiunta", $"{r[0]} in \"{group.DisplayName}\"", ToolTipIcon.Info, force: true);
                    if (_openedUrl && _url == url)
                    {
                        // da ora è una stazione dell'elenco
                        _openedUrl = false;
                        _group = group.Name;
                        _station = r[0].Trim();
                        _settings.LastGroup = _group;
                        _settings.LastStation = _station;
                        _settings.Save();
                    }
                    return;
                }
                MessageBox.Show(error, "Aggiungi alle stazioni", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                name = r[0];
            }
        }

        #endregion

        #region In riproduzione, scorciatoie, timer, sveglia

        /// <summary>Preferenze ▸ Aspetto della finestra In riproduzione: skin del mese, classica o un mese fisso.</summary>
        private ToolStripMenuItem SkinMenu()
        {
            var menu = new ToolStripMenuItem("Aspetto della finestra In riproduzione");
            void Choose(string value)
            {
                _settings.Skin = value;
                _settings.Save();
                if (_nowPlaying == null || _nowPlaying.IsDisposed) return;
                string radio = RadioDial.StyleFor(value);
                if (_nowPlaying.IsRadio == (radio != null))
                {
                    _nowPlaying.ApplySkin(MonthSkin.For(value, DateTime.Now));
                    _nowPlaying.SetRadioStyle(radio);
                    return;
                }
                bool visible = _nowPlaying.Visible;   // dalla finestra normale alla radio, o al contrario: si riapre con la sua dimensione
                _nowPlaying.Close();
                if (visible) ShowNowPlaying();
            }
            var current = MonthSkin.All[DateTime.Now.Month - 1];
            var auto = Item($"Skin del mese (automatica: ora {current.Name})", () => Choose("auto"));
            auto.Checked = _settings.Skin == "auto" || string.IsNullOrEmpty(_settings.Skin);
            var classic = Item("Classica (grigio di Windows)", () => Choose("classic"));
            classic.Checked = _settings.Skin == "classic";
            menu.DropDownItems.Add(auto);
            menu.DropDownItems.Add(classic);
            menu.DropDownItems.Add(new ToolStripSeparator());
            foreach (var (text, value) in new[] { ("Radio d'epoca (chiara o scura come Windows)", "radio"), ("Radio d'epoca chiara", "radio-light"), ("Radio d'epoca scura", "radio-dark") })
            {
                var item = Item(text, () => Choose(value));
                item.Checked = _settings.Skin == value;
                menu.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            foreach (var k in MonthSkin.All)
            {
                string value = k.Month.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var item = Item($"Sempre {k.Name} ({k.Theme})", () => Choose(value));
                item.Checked = _settings.Skin == value;
                menu.DropDownItems.Add(item);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            var hide = Item("Barra del titolo solo al passaggio del mouse", () => SetHideTitle(!_settings.NowPlayingHideTitle));
            hide.Checked = _settings.NowPlayingHideTitle;
            menu.DropDownItems.Add(hide);
            return menu;
        }

        /// <summary>Barra del titolo solo al passaggio del mouse: la finestra si riapre nello stesso posto con l'altro aspetto.</summary>
        private void SetHideTitle(bool hide)
        {
            _settings.NowPlayingHideTitle = hide;
            _settings.Save();
            if (_nowPlaying == null || _nowPlaying.IsDisposed || !_nowPlaying.Visible) return;
            var old = _nowPlaying;
            old.Close();          // salva posizione e dimensione
            ShowNowPlaying();
        }

        private void ToggleNowPlaying()
        {
            if (_nowPlaying != null && !_nowPlaying.IsDisposed && _nowPlaying.Visible)
            {
                _nowPlaying.Close();
                return;
            }
            ShowNowPlaying();
        }

        private void ShowNowPlaying()
        {
            if (_nowPlaying == null || _nowPlaying.IsDisposed)
            {
                string radio = RadioDial.StyleFor(_settings.Skin);
                _nowPlaying = new NowPlayingWindow(_settings.NowPlayingOnTop, radio != null ? _settings.NowPlayingRadioBounds : _settings.NowPlayingBounds,
                                                   _settings.NowPlayingHideTitle, radio);
                _nowPlaying.SetRadioStyle(radio);
                _nowPlaying.StationChosen += name => { var st = _bookmarks.StationNamed(name, _dialGroup); if (st != null) PlayStation(_dialGroup, st); };
                _nowPlaying.HideTitleChanged += SetHideTitle;
                _nowPlaying.BoundsSaved += b => { if (radio != null) _settings.NowPlayingRadioBounds = b; else _settings.NowPlayingBounds = b; _settings.Save(); };
                _nowPlaying.ApplySkin(MonthSkin.For(_settings.Skin, DateTime.Now));
                _skinMonth = DateTime.Now.Month;
                _nowPlaying.Favorite += () => { if (!_track.IsEmpty) AddFavorite(_track.Title, _track.Artist, _station); UpdateNowPlaying(); };
                _nowPlaying.Toggle += TogglePlay;
                _nowPlaying.Previous += () => { if (_episode != null) SeekEpisode(-30); else Step(-1); };
                _nowPlaying.Next += () => { if (_episode != null) SeekEpisode(+30); else Step(+1); };
                _nowPlaying.OpenSite += () => { if (_url != null && _station != null) OpenStationSite(); };
                _nowPlaying.Follow += () => { if (_currentShow != null && !_currentShow.FromService) ToggleFollow(_currentShow); };
                _nowPlaying.VolumeChanged += v => SetVolume(v, false);
                _nowPlaying.Dropped += PlayDropped;
                _nowPlaying.OnTopChanged += on => { _settings.NowPlayingOnTop = on; _settings.Save(); };
                _nowPlaying.UpdateClicked += UpdateFromWindow;
                _nowPlaying.SeekTo += SeekEpisodeTo;
                UpdateNowPlayingVersion();
                _nowPlaying.FormClosing += (s, e) =>
                {
                    // anche chiudendo (o uscendo) si ricorda dove era e quanto era grande
                    var w = (NowPlayingWindow)s;
                    var bounds = w.WindowState == FormWindowState.Normal ? w.Bounds : w.RestoreBounds;
                    if (w.IsRadio) _settings.NowPlayingRadioBounds = bounds; else _settings.NowPlayingBounds = bounds;
                    _settings.Save();
                };
                _nowPlaying.FormClosed += (s, e) =>
                {
                    if (!_quitting) { _settings.NowPlayingVisible = false; _settings.Save(); }
                    _nowPlaying = null;
                };
            }
            _settings.NowPlayingVisible = true;
            _settings.Save();
            UpdateNowPlaying();
            Ui.Bring(_nowPlaying);
            RefreshImage();
        }

        private void UpdateNowPlaying()
        {
            if (_nowPlaying == null || _nowPlaying.IsDisposed) return;
            var state = _player.State;
            _nowPlaying.SetSeekButtons(_episode != null);
            if (_episode == null) _nowPlaying.SetProgress(-1, 0);
            UpdateDial(state);
            if (_episode != null)
            {
                _nowPlaying.SetProgress(state == PlayerState.Playing ? _player.Position : _episodeStart,
                                        _player.Duration > 0 ? _player.Duration : _episode.Duration);
                // puntata: titolo, programma e data, tempo; pausa vera e ±30 secondi
                _nowPlaying.Show(state == PlayerState.Stopped ? "In pausa · " + _episode.Title : _episode.Title, _station, EpisodeClock(), _player.Format,
                                 state == PlayerState.Connecting ? "Connessione…" : "In pausa", state == PlayerState.Playing,
                                 state != PlayerState.Stopped, false, _player.Volume, canFavorite: false);
                return;
            }
            string stateText = state == PlayerState.Connecting ? "Connessione…" : state == PlayerState.Playing ? "In riproduzione" : "Spenta";
            bool favorite = !_track.IsEmpty && _favorites.Find(_track.Title, _track.Artist) != null;
            bool showOnAir = state == PlayerState.Playing && _track.IsEmpty && _currentShow != null;
            if (showOnAir)
            {
                string times = Shows.DescribeTimes(_currentShow, DateTime.Now);
                _nowPlaying.Show(_currentShow.Name, _currentShow.Subtitle + (times != null ? " · " + times : ""), _nextText != null ? StationWithFm() + " · " + _nextText : StationWithFm(),
                                 _player.Format, stateText, true, true, false, _player.Volume,
                                 _currentShow.FromService ? (bool?)null : _settings.FollowedShows.Contains(Shows.FollowKey(_currentShow)),
                                 canFavorite: false);
                return;
            }
            // durante una canzone, accanto alla stazione il programma in onda (palinsesto)
            string stationLine = state == PlayerState.Playing && _currentShow != null && !_track.IsEmpty ? StationWithFm() + " · " + _currentShow.Name : StationWithFm();
            _nowPlaying.Show(state == PlayerState.Playing ? _track.Title : "", state == PlayerState.Playing ? _track.Artist : "",
                             stationLine, _player.Format, stateText, state == PlayerState.Playing, state != PlayerState.Stopped, favorite, _player.Volume);
        }

        private string _dialGroup;   // gruppo delle stazioni sulla scala della radio d'epoca

        /// <summary>Radio d'epoca: le stazioni del gruppo in ascolto (o del primo che ne ha) e l'orario del programma in onda.</summary>
        private void UpdateDial(PlayerState state)
        {
            if (!_nowPlaying.IsRadio) return;
            var group = _bookmarks.Groups.FirstOrDefault(g => !_openedUrl && g.Name == _group && g.Stations.Count > 0) ?? _bookmarks.Groups.FirstOrDefault(g => g.Stations.Count > 0);
            _dialGroup = group?.Name;
            var names = group?.Stations.Select(s => s.Name).ToList() ?? new List<string>();
            int current = !_openedUrl && _dialGroup == _group ? names.IndexOf(_station) : -1;
            string start = "", end = "";
            double at = -1;
            var now = DateTime.Now;
            var slot = state == PlayerState.Playing && _currentShow != null ? Shows.SlotOnAir(_currentShow, now) : null;
            if (slot != null)
            {
                var (a, b) = slot.Value;
                int length = (b - a + 1440) % 1440, passed = (now.Hour * 60 + now.Minute - a + 1440) % 1440;
                if (length == 0) length = 1440;
                string Hm(int m) => $"{(m == 1440 ? 24 : m / 60 % 24)}:{m % 60:00}";
                start = Hm(a);
                end = Hm(b);
                at = (double)passed / length;
            }
            _nowPlaying.SetDial(names, current, _bookmarks.StationCount > 0, start, end, at);
        }

        /// <summary>Copertina del brano (o logo della stazione) per la finestra In riproduzione.</summary>
        private void RefreshImage()
        {
            if (_nowPlaying == null || _nowPlaying.IsDisposed) return;
            _imageCts?.Cancel();
            var cts = new CancellationTokenSource();
            _imageCts = cts;
            var track = _track;
            string official = _trackCover, station = _station, url = _url, image = _image;
            string showImage = track.IsEmpty ? _currentShow?.Image : null;
            var showOnAir = track.IsEmpty ? _currentShow : null;
            bool playing = _player.State != PlayerState.Stopped;
            Task.Run(async () =>
            {
                byte[] data = null;
                if (playing && !track.IsEmpty) data = await ImageCache.CoverAsync(track.Title, track.Artist, official, cts.Token).ConfigureAwait(false);
                if (data == null && !string.IsNullOrEmpty(showImage))
                {
                    try { if (File.Exists(showImage)) data = File.ReadAllBytes(showImage); } catch (Exception) { }
                }
                if (data == null && playing && showOnAir != null && !string.IsNullOrEmpty(showOnAir.Cover))
                    data = await ImageCache.CoverAsync(null, null, showOnAir.Cover, cts.Token).ConfigureAwait(false);
                if (data == null && playing && showOnAir != null && showOnAir.BuiltIn)
                    data = await ImageCache.ShowCoverAsync(showOnAir, cts.Token).ConfigureAwait(false);
                if (data == null && url != null) data = await ImageCache.LogoAsync(station, url, image, cts.Token).ConfigureAwait(false);
                return data;
            }, cts.Token).ContinueWith(t =>
            {
                if (cts.IsCancellationRequested || _nowPlaying == null || _nowPlaying.IsDisposed) return;
                _nowPlaying.SetImage(t.Status == TaskStatus.RanToCompletion ? ImageCache.ToImage(t.Result) : null);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>Volume scelto dall'utente (menu, finestra, tastiera): ferma i volumi automatici.</summary>
        private void SetVolume(int volume, bool announce)
        {
            volume = Math.Max(0, Math.Min(100, volume));
            _fadeTarget = -1;
            _player.Volume = volume;
            _settings.Volume = volume;
            if (_settings.StationVolumesEnabled && StationKey != null) _settings.StationVolumes[StationKey] = volume;
            UpdateNowPlaying();
            if (announce) Notify($"Volume {volume}%", _station ?? " ", ToolTipIcon.None, force: true);
        }

        private void RegisterHotKeys(bool announce)
        {
            if (_hotKeys == null)
            {
                _hotKeys = new HotKeys();
                _hotKeys.Pressed += OnHotKey;
            }
            var failed = _hotKeys.Register();
            if (failed.Count > 0)
            {
                Log.Write("Scorciatoie già usate da altri programmi: " + string.Join("; ", failed));
                if (announce) Notify("Alcune scorciatoie sono già usate", string.Join("\n", failed.Take(4)), ToolTipIcon.Info, force: true);
            }
        }

        private void OnHotKey(HotKey key)
        {
            switch (key)
            {
                case HotKey.TogglePlay:
                case HotKey.MediaPlayPause:
                    TogglePlay();
                    break;
                case HotKey.MediaStop:
                    if (_player.State != PlayerState.Stopped) Stop();
                    break;
                case HotKey.Favorite:
                    if (_player.State == PlayerState.Playing && !_track.IsEmpty) AddFavorite(_track.Title, _track.Artist, _station);
                    else Notify("Nessun brano da aggiungere", "Il titolo del brano non è disponibile", ToolTipIcon.Info, force: true);
                    break;
                case HotKey.NextStation:
                case HotKey.MediaNext:
                    Step(+1);
                    break;
                case HotKey.PreviousStation:
                case HotKey.MediaPrevious:
                    Step(-1);
                    break;
                case HotKey.VolumeUp:
                    SetVolume(_settings.Volume + 5, true);
                    break;
                case HotKey.VolumeDown:
                    SetVolume(_settings.Volume - 5, true);
                    break;
            }
        }

        private ToolStripMenuItem SleepMenu()
        {
            string title = "Timer di spegnimento";
            if (_sleepAt != null)
            {
                int left = Math.Max(1, (int)Math.Ceiling((_sleepAt.Value - DateTime.Now).TotalMinutes));
                title = $"Timer di spegnimento: {left} min";
            }
            var menu = new ToolStripMenuItem(title) { Checked = _sleepAt != null };
            if (_sleepAt != null)
            {
                menu.DropDownItems.Add(Item($"Annulla (spegne alle {_sleepAt.Value:HH:mm})", () => CancelSleep(true)));
                menu.DropDownItems.Add(new ToolStripSeparator());
            }
            foreach (int m in new[] { 15, 30, 45, 60, 90, 120 })
            {
                int minutes = m;
                menu.DropDownItems.Add(Item(minutes < 60 ? $"{minutes} minuti" : minutes == 60 ? "1 ora" : $"{minutes / 60.0:0.#} ore".Replace('.', ','),
                                            () => StartSleep(minutes), _player.State != PlayerState.Stopped || _url != null));
            }
            return menu;
        }

        private void StartSleep(int minutes)
        {
            if (_player.State == PlayerState.Stopped) Play();
            if (_sleepFading) _player.Volume = _settings.Volume;
            _sleepFading = false;
            _sleepAt = DateTime.Now.AddMinutes(minutes);
            Log.Write($"Timer di spegnimento: {minutes} minuti");
            Notify("Timer di spegnimento", $"La radio si spegne alle {_sleepAt.Value:HH:mm}", ToolTipIcon.Info, force: true);
        }

        private void CancelSleep(bool announce)
        {
            _sleepAt = null;
            if (_sleepFading) _player.Volume = _settings.Volume;
            _sleepFading = false;
            if (announce) Notify("Timer di spegnimento annullato", _station ?? " ", ToolTipIcon.Info, force: true);
        }

        /// <summary>Ogni secondo: timer di spegnimento (con volume che cala nell'ultimo mezzo minuto), sveglia, volume crescente.</summary>
        private void Tick()
        {
            var now = DateTime.Now;
            if (_sleepAt != null)
            {
                double left = (_sleepAt.Value - now).TotalSeconds;
                if (left <= 0)
                {
                    Log.Write("Timer di spegnimento: radio spenta");
                    _sleepAt = null;
                    Stop();
                    _player.Volume = _settings.Volume;
                    _sleepFading = false;
                    Notify("Timer di spegnimento", "Radio spenta. Buonanotte!", ToolTipIcon.Info, force: true);
                }
                else if (left <= 30)
                {
                    _sleepFading = true;
                    _player.Volume = (int)Math.Round(_settings.Volume * left / 30.0);
                }
            }
            if (_fadeTarget >= 0 && now.Second % 3 == 0)
            {
                // volume crescente della sveglia: +1/40 del volume ogni 3 secondi, 2 minuti in tutto
                int step = Math.Max(1, _fadeTarget / 40);
                int v = Math.Min(_fadeTarget, _player.Volume + step);
                _player.Volume = v;
                if (v >= _fadeTarget) _fadeTarget = -1;
                UpdateNowPlaying();
            }
            if (now.Month != _skinMonth && _nowPlaying != null && !_nowPlaying.IsDisposed)
            {
                _skinMonth = now.Month;
                _nowPlaying.ApplySkin(MonthSkin.For(_settings.Skin, now));
            }
            UpdateCurrentShow(now);
            if (now.Second == 0 && now.Minute % 30 == 0) { CheckForUpdates(false); LoadSeries(); }   // e i nuovi episodi delle serie seguite   // ogni mezz'ora si guarda se è passato un giorno
            if ((now - _lastAlarmCheck).TotalSeconds >= 15)
            {
                _lastAlarmCheck = now;
                CheckAlarm(now);
                CheckFollowedShows(now);
            }
            if (now >= _nextSync) SyncStations(false);
            if (now >= _nextSchedulesCheck) RefreshSchedules();
            if (now.Second == 0 && _episode == null && _currentShow != null) UpdateNowPlaying();   // "mancano N min"
            if (_episode != null && _player.State == PlayerState.Playing)
            {
                SaveEpisodePosition(false);
                UpdateNowPlaying();   // il tempo della puntata
            }
        }

        private void CheckAlarm(DateTime now)
        {
            if (!_settings.AlarmEnabled) return;
            DateTime? last = DateTime.TryParseExact(_settings.AlarmLastFired, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                                                     System.Globalization.DateTimeStyles.None, out var d) ? d : (DateTime?)null;
            if (!Alarm.ShouldFire(now, _settings.AlarmMinutes, _settings.AlarmDays, last)) return;
            _settings.AlarmLastFired = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            _settings.Save();
            var st = _settings.AlarmGroup != null && _settings.AlarmStation != null ? _bookmarks.StationNamed(_settings.AlarmStation, _settings.AlarmGroup) : null;
            if (st == null)
            {
                Notify("⏰ Radiosveglia", $"La stazione «{_settings.AlarmStation}» non è più nell'elenco", ToolTipIcon.Warning, force: true);
                return;
            }
            Log.Write($"Radiosveglia: accendo «{st.Name}»");
            int target = _settings.Volume;
            if (_settings.StationVolumesEnabled && _settings.StationVolumes.TryGetValue(_settings.AlarmGroup + "\n" + st.Name, out int sv)) target = sv;
            if (_settings.AlarmFadeIn)
            {
                _player.Volume = Math.Max(1, target / 10);
                _fadeTarget = target;
            }
            PlayStation(_settings.AlarmGroup, st);
            Notify("⏰ Radiosveglia", $"Buongiorno! {st.Name}", ToolTipIcon.Info, force: true);
        }

        private void ConfigureAlarm()
        {
            var stations = AllStations().Select(x => (x.group.Name, x.station.Name)).ToList();
            if (stations.Count == 0) { MessageBox.Show("Non ci sono stazioni da scegliere.", "Radiosveglia"); return; }
            var current = new AlarmDialog.Result
            {
                Enabled = _settings.AlarmEnabled || _settings.AlarmStation == null,
                Minutes = _settings.AlarmMinutes,
                Days = _settings.AlarmDays,
                Group = _settings.AlarmGroup ?? _group,
                Station = _settings.AlarmStation ?? _station,
                FadeIn = _settings.AlarmFadeIn,
            };
            var r = AlarmDialog.Ask(current, stations);
            if (r == null) return;
            _settings.AlarmEnabled = r.Enabled;
            _settings.AlarmMinutes = r.Minutes;
            _settings.AlarmDays = r.Days;
            _settings.AlarmGroup = r.Group;
            _settings.AlarmStation = r.Station;
            _settings.AlarmFadeIn = r.FadeIn;
            // se l'ora scelta è appena passata, oggi non suona più
            if (r.Enabled && Alarm.ShouldFire(DateTime.Now, r.Minutes, r.Days, null))
                _settings.AlarmLastFired = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            _settings.Save();
            if (r.Enabled)
            {
                var next = Alarm.NextFire(DateTime.Now, r.Minutes, r.Days);
                Notify("⏰ Radiosveglia attiva", $"{r.Station}, {Alarm.DescribeMinutes(r.Minutes)} {Alarm.DescribeDays(r.Days)}" +
                       (next.HasValue ? $"\nProssima: {next.Value:dddd d MMMM, HH:mm}" : ""), ToolTipIcon.Info, force: true);
            }
            else Notify("Radiosveglia disattivata", " ", ToolTipIcon.Info, force: true);
        }

        #endregion

        #region Volume per stazione, uscita audio, pausa automatica, aggiornamenti

        /// <summary>Il volume ricordato per la stazione che sta per partire (non durante il volume crescente della sveglia).</summary>
        private void ApplyStationVolume()
        {
            if (!_settings.StationVolumesEnabled || _fadeTarget >= 0 || StationKey == null) return;
            if (!_settings.StationVolumes.TryGetValue(StationKey, out int v) || v == _settings.Volume) return;
            _player.Volume = v;
            _settings.Volume = v;
            UpdateNowPlaying();
        }

        private static int OutputDeviceNumber(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            foreach (var (number, n) in Player.OutputDevices()) if (n == name) return number;
            Log.Write($"Uscita audio «{name}» non collegata: uso quella predefinita");
            return -1;
        }

        private ToolStripMenuItem OutputMenu()
        {
            var menu = new ToolStripMenuItem("Uscita audio");
            var devices = Player.OutputDevices();
            bool found = devices.Any(d => d.name == _settings.OutputDevice);
            void Choose(string name)
            {
                _settings.OutputDevice = name;
                _settings.Save();
                _player.OutputDevice = OutputDeviceNumber(name);
                Log.Write("Uscita audio: " + (name ?? "predefinita di Windows"));
                if (_player.State != PlayerState.Stopped) Play();   // la radio riparte sull'uscita scelta
            }
            var standard = Item("Predefinita di Windows", () => Choose(null));
            standard.Checked = !found;
            menu.DropDownItems.Add(standard);
            if (devices.Count > 0) menu.DropDownItems.Add(new ToolStripSeparator());
            foreach (var (_, name) in devices)
            {
                string n = name;
                var item = Item(Escape(n), () => Choose(n));
                item.Checked = found && n == _settings.OutputDevice;
                menu.DropDownItems.Add(item);
            }
            return menu;
        }

        /// <summary>Win+L: la radio si spegne; allo sblocco si riaccende (se era accesa e l'opzione è attiva).</summary>
        private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            _ui.Post(_ =>
            {
                if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock)
                {
                    if (!_settings.PauseOnLock || _player.State == PlayerState.Stopped) return;
                    Log.Write("PC bloccato: spengo la radio");
                    Stop();
                    _pausedByLock = true;
                }
                else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock)
                {
                    if (!_pausedByLock) return;
                    _pausedByLock = false;
                    if (!_settings.ResumeAfterUnlock || _url == null) return;
                    Log.Write("PC sbloccato: riaccendo la radio");
                    Play();
                }
            }, null);
        }

        /// <summary>Guarda su GitHub (attraverso il proxy) se c'è una versione per Windows più nuova.</summary>
        /// <summary>Scarica da GitHub i palinsesti aggiornati (una volta al giorno); se non risponde restano quelli che ci sono.</summary>
        private void RefreshSchedules()
        {
            _nextSchedulesCheck = DateTime.Now.AddHours(24);
            Task.Run(async () =>
            {
                using (var r = await Net.GetHeadersAsync(new Uri(Shows.OnlineUrl), false, TimeSpan.FromSeconds(20), CancellationToken.None).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) throw new NetException($"HTTP {(int)r.StatusCode}");
                    return await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }).ContinueWith(t =>
            {
                if (t.IsFaulted) { Log.Write("Palinsesti non aggiornati da GitHub: " + t.Exception?.GetBaseException().Message); return; }
                var radios = Shows.ParseBuiltIn(Shows.MergeSchedules(BundledSchedules(), t.Result));
                if (Shows.ParseBuiltIn(t.Result).Count == 0) { Log.Write("Palinsesti da GitHub non validi: si tengono quelli di prima"); return; }
                try
                {
                    string old = File.Exists(SchedulesCache) ? File.ReadAllText(SchedulesCache, Encoding.UTF8) : null;
                    if (old == t.Result) return;
                    Ui.WriteText(SchedulesCache, t.Result);
                }
                catch (Exception e) { Log.Write("Palinsesti non salvati: " + e.Message); }
                BuiltInSchedules = radios;
                Log.Write($"Palinsesti aggiornati da GitHub: {string.Join(", ", radios.Select(x => x.Name))}");
                UpdateCurrentShow(DateTime.Now);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>Frequenza FM della stazione in ascolto nel luogo scelto in Preferenze ("FM 90.3 a Roma"), oppure null.</summary>
        private string FmText(bool withOthers)
        {
            if (string.IsNullOrEmpty(_settings.FmPlace) || _url == null) return null;
            var freqs = Shows.FmFor(Shows.RadioForUrl(BuiltInSchedules, _url), _settings.FmPlace, out bool other);
            string text = Shows.DescribeFm(freqs, withOthers);
            if (text == null || !withOthers) return text;
            string place = Shows.FmPlaces.FirstOrDefault(p => p.code == _settings.FmPlace).name ?? "";
            return text + " · " + place + (other ? (_settings.FmPlace.EndsWith("-città") ? " (provincia)" : " (città)") : "");
        }

        private string StationWithFm()
        {
            string fm = FmText(false);
            return fm != null && _station != null ? _station + " · " + fm : _station;
        }

        private ToolStripMenuItem FmMenu()
        {
            var menu = new ToolStripMenuItem("Frequenze FM");
            menu.ToolTipText = "Accanto alla stazione, la frequenza su cui la ascolti anche con una radio normale nella tua zona";
            var none = Item("Non mostrarle", () => { _settings.FmPlace = null; _settings.Save(); UpdateNowPlaying(); });
            none.Checked = string.IsNullOrEmpty(_settings.FmPlace);
            menu.DropDownItems.Add(none);
            menu.DropDownItems.Add(new ToolStripSeparator());
            foreach (var (code, name) in Shows.FmPlaces)
            {
                string c = code;
                var it = Item(name, () => { _settings.FmPlace = c; _settings.Save(); UpdateNowPlaying(); });
                it.Checked = _settings.FmPlace == code;
                menu.DropDownItems.Add(it);
            }
            return menu;
        }

        #region Sito della stazione

        private readonly Dictionary<string, string> _homepages = new Dictionary<string, string>();   // indirizzo → sito trovato (null = nessuno)

        /// <summary>
        /// Il sito della stazione in ascolto: quello salvato nell'elenco, altrimenti lo si cerca (Radio Browser, poi
        /// l'intestazione icy-url della radio) e lo si salva; se non si trova, una ricerca sul web.
        /// </summary>
        private void OpenStationSite()
        {
            string station = _station, group = _group, url = _url;
            var st = !_openedUrl ? _bookmarks.StationNamed(station, group) : null;
            if (st?.Homepage != null) { Ui.OpenInBrowser(st.Homepage); return; }
            if (_homepages.TryGetValue(url, out var known)) { Ui.OpenInBrowser(known ?? Homepage.SearchUrl(station)); return; }
            Task.Run(() => FindHomepage(url)).ContinueWith(t =>
            {
                string site = t.Status == TaskStatus.RanToCompletion ? t.Result : null;
                _homepages[url] = site;
                Log.Write($"Sito di {station}: {site ?? "non trovato, ricerca sul web"}");
                if (site != null && st != null) SaveHomepage(group, station, site);
                Ui.OpenInBrowser(site ?? Homepage.SearchUrl(station));
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private static string FindHomepage(string url)
        {
            foreach (var server in RadioBrowser.Servers.Take(2))
            {
                try
                {
                    using (var r = Net.GetHeadersAsync(new Uri(RadioBrowser.ByUrlUrl(server, url)), false, TimeSpan.FromSeconds(6), CancellationToken.None).GetAwaiter().GetResult())
                    {
                        if (!r.IsSuccessStatusCode) continue;
                        string site = Homepage.FromRadioBrowserJson(r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                        if (site != null) return site;
                        break;   // il server risponde ma non la conosce
                    }
                }
                catch (Exception e) { Log.Write($"Radio Browser {server}: {e.Message}"); }
            }
            try
            {
                // molte radio mandano il loro sito insieme all'audio
                using (var r = Net.GetHeadersAsync(new Uri(url), true, TimeSpan.FromSeconds(6), CancellationToken.None).GetAwaiter().GetResult())
                    return Homepage.Clean(Net.Header(r, "icy-url"));
            }
            catch (Exception e)
            {
                Log.Write("icy-url non letto: " + e.Message);
                return null;
            }
        }

        /// <summary>Salva il sito trovato nella stazione (così si sincronizza e la prossima volta si apre subito).</summary>
        private void SaveHomepage(string group, string station, string site)
        {
            try
            {
                var doc = BookmarksDocument.Parse(File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8), out _);
                var ds = doc?.GroupNamed(group)?.Stations.FirstOrDefault(x => x.Name == station);
                if (ds == null) return;
                doc.SetHomepage(ds, site);
                string error = SaveBookmarks(doc.ToJson());
                if (error != null) Log.Write("Sito non salvato: " + error);
            }
            catch (Exception e) { Log.Write("Sito non salvato: " + e.Message); }
        }

        #endregion

        #region Sincronizzazione delle stazioni

        private bool SyncEnabled => !string.IsNullOrEmpty(_settings.SyncToken);

        /// <summary>Preferenze ▸ Sincronizza le stazioni: stesso elenco su tutti i computer, attraverso GitHub.</summary>
        private ToolStripMenuItem SyncMenu()
        {
            var menu = new ToolStripMenuItem("Sincronizza le stazioni");
            if (!SyncEnabled)
            {
                menu.DropDownItems.Add(Item("Attiva con GitHub…", SetUpSync));
                menu.DropDownItems.Add(Item("Stesso elenco su tutti i computer (Windows e Mac)", null, false));
                return menu;
            }
            menu.Text = "Sincronizza le stazioni ✓";
            menu.DropDownItems.Add(Item(_syncing ? "Sincronizzazione in corso…" : "Sincronizza adesso", () => SyncStations(true), !_syncing));
            DateTime? last = string.IsNullOrEmpty(_settings.SyncLast) ? (DateTime?)null : FavoriteTracks.ParseDate(_settings.SyncLast);
            if (_settings.SyncError != null)
                menu.DropDownItems.Add(Item("Non riuscita: " + _settings.SyncError, null, false));
            else if (last.HasValue)
            {
                var t = last.Value.ToLocalTime();
                menu.DropDownItems.Add(Item($"Ultima: {(t.Date == DateTime.Today ? "oggi" : t.ToString("d/M"))} alle {t:H:mm}", null, false));
            }
            if (!string.IsNullOrEmpty(_settings.SyncGistUrl))
                menu.DropDownItems.Add(Item("Apri l'elenco su GitHub", () => Ui.OpenInBrowser(_settings.SyncGistUrl)));
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(Item("Cambia la chiave di GitHub…", SetUpSync));
            menu.DropDownItems.Add(Item("Disattiva su questo computer", DisableSync));
            return menu;
        }

        private void SetUpSync()
        {
            var answer = MessageBox.Show(
                "Con la sincronizzazione tutti i computer con RadioTray (Windows e Mac) hanno lo stesso elenco di stazioni: " +
                "quando ne aggiungi, modifichi o elimini una, gli altri la ricevono entro pochi minuti.\n\n" +
                "L'elenco si salva in un Gist segreto sul tuo account GitHub. Serve una chiave di GitHub con il solo permesso \"gist\" " +
                "(la stessa per tutti i computer).\n\n" +
                "Apro la pagina di GitHub per creare la chiave? Scegli la scadenza (anche \"No expiration\"), premi \"Generate token\" " +
                "e copia la chiave che compare.\n\n(No = ho già la chiave)",
                "Sincronizza le stazioni", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (answer == DialogResult.Cancel) return;
            if (answer == DialogResult.Yes) Ui.OpenInBrowser(BookmarksSync.NewTokenUrl);
            string token = InputDialog.Ask("Sincronizza le stazioni",
                "Incolla la chiave di GitHub (comincia con ghp_ oppure github_pat_). Resta su questo computer, cifrata.", "", "Attiva", 34);
            if (string.IsNullOrWhiteSpace(token)) return;
            token = token.Trim();
            if (token.Length < 20 || token.IndexOf(' ') >= 0)
            {
                MessageBox.Show("Questa non sembra una chiave di GitHub.", "Sincronizza le stazioni", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _settings.SyncToken = StationSync.Protect(token);
            _settings.SyncError = null;
            _settings.Save();
            Log.Write("Sincronizzazione delle stazioni attivata");
            SyncStations(true);
        }

        private void DisableSync()
        {
            _settings.SyncToken = null;
            _settings.SyncGistId = null;
            _settings.SyncError = null;
            _settings.Save();
            StationSync.Forget();
            Log.Write("Sincronizzazione delle stazioni disattivata su questo computer");
            Notify("Sincronizzazione disattivata", "Le stazioni di questo computer restano come sono; l'elenco su GitHub non si tocca.", ToolTipIcon.Info, force: true);
        }

        private void SyncStations(bool manual)
        {
            _nextSync = DateTime.Now.AddMinutes(5);
            if (_syncing || !SyncEnabled) return;
            string token = StationSync.Unprotect(_settings.SyncToken);
            if (token == null)
            {
                _settings.SyncError = "la chiave di GitHub va inserita di nuovo";
                _settings.Save();
                return;
            }
            _syncing = true;
            string gistId = _settings.SyncGistId;
            Task.Run(() => StationSync.RunAsync(token, gistId)).ContinueWith(t =>
            {
                _syncing = false;
                if (t.IsFaulted)
                {
                    string why = t.Exception?.GetBaseException().Message;
                    bool newError = why != _settings.SyncError;
                    _settings.SyncError = why;
                    _settings.Save();
                    Log.Write("Sincronizzazione delle stazioni non riuscita: " + why);
                    if (manual || newError) Notify("Sincronizzazione delle stazioni non riuscita", why, ToolTipIcon.Warning, force: manual);
                    return;
                }
                var res = t.Result;
                _settings.SyncGistId = res.GistId;
                _settings.SyncGistUrl = res.GistUrl;
                _settings.SyncLast = FavoriteTracks.FormatDate(DateTime.UtcNow);
                _settings.SyncError = null;
                _settings.Save();
                if (res.PodcastJson != null)
                {
                    // posizioni, ascoltate e coda dei podcast arrivate dal sito o dagli altri computer
                    var merged = PodcastState.Merge(_podcastState, PodcastState.Parse(res.PodcastJson));
                    if (!merged.Same(_podcastState)) { _podcastState = merged; SavePodcastState(false); }
                    if (_podcastShows != null && _podcastState.AddedAt != _podcastsAddedAt) LoadPodcasts(true);   // aggiunto o tolto un podcast dal sito
                }
                if (res.SeriesJson != null)
                {
                    // serie seguite ed episodi visti arrivati dal sito delle serie TV o dagli altri computer
                    var merged = SeriesState.Merge(_seriesState, SeriesState.Parse(res.SeriesJson));
                    bool newFollow = merged.Followed.Any(id => !_seriesEpisodes.ContainsKey(id));
                    if (!merged.Same(_seriesState)) { _seriesState = merged; SaveSeriesState(false); }
                    if (newFollow) LoadSeries(true);
                }
                if (res.TracksChanges != null)
                {
                    // brani preferiti arrivati dal sito o dagli altri computer
                    _favorites = FavoriteTracks.FromFile(AppPaths.Favorites, out _) ?? _favorites;
                    if (_favoritesWindow != null && !_favoritesWindow.IsDisposed) _favoritesWindow.Refill();
                    UpdateNowPlaying();
                    Log.Write("Brani preferiti sincronizzati: " + res.TracksChanges);
                }
                if (res.Changes != null)
                {
                    _quietReload = true;
                    LoadBookmarks(false);
                    Notify("Stazioni sincronizzate", res.Changes + (res.TracksChanges != null ? "; " + res.TracksChanges : "") + " (dagli altri computer)", ToolTipIcon.Info, force: manual);
                }
                else if (res.TracksChanges != null && manual)
                {
                    Notify("Brani preferiti sincronizzati", res.TracksChanges + " (dal sito o dagli altri computer)", ToolTipIcon.Info, force: true);
                }
                else if (manual)
                {
                    Notify("Stazioni sincronizzate",
                           res.Created ? "Elenco salvato su GitHub: ora attiva la sincronizzazione sugli altri computer con la stessa chiave."
                           : res.Uploaded ? "Modifiche inviate a GitHub." : "Nessuna novità: l'elenco è già uguale.",
                           ToolTipIcon.Info, force: true);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        #endregion

        private void CheckForUpdates(bool manual)
        {
            if (_checkingUpdates || _installing) return;
            bool quiet = false;
            if (!manual)
            {
                if (!_settings.CheckUpdates) return;
                DateTime? last = string.IsNullOrEmpty(_settings.LastUpdateCheck) ? (DateTime?)null : FavoriteTracks.ParseDate(_settings.LastUpdateCheck);
                bool due = UpdateCheck.IsDue(last, DateTime.UtcNow);
                if (!due && _launchUpdateCheckDone) return;
                quiet = !due;
            }
            _launchUpdateCheckDone = true;
            _checkingUpdates = true;
            string current = Application.ProductVersion.Split('+')[0];
            Task.Run(async () =>
            {
                using (var r = await Net.GetHeadersAsync(new Uri(UpdateCheck.LatestReleaseUrl), false, TimeSpan.FromSeconds(15), CancellationToken.None).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) throw new NetException($"GitHub risponde HTTP {(int)r.StatusCode}");
                    return UpdateCheck.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
            }).ContinueWith(t =>
            {
                _checkingUpdates = false;
                if (t.IsFaulted)
                {
                    string why = t.Exception?.GetBaseException().Message;
                    Log.Write("Controllo degli aggiornamenti non riuscito: " + why);
                    if (manual) Notify("Controllo degli aggiornamenti non riuscito", why, ToolTipIcon.Warning, force: true);
                    return;
                }
                _settings.LastUpdateCheck = FavoriteTracks.FormatDate(DateTime.UtcNow);
                _settings.Save();
                var release = t.Result;
                if (release != null && UpdateCheck.IsNewer(release.WindowsVersion, current))
                {
                    Log.Write($"Nuova versione disponibile: {release.WindowsVersion} ({release.PageUrl})");
                    _availableRelease = release;
                    UpdateNowPlayingVersion();
                    if (quiet) return;
                    if (_settings.InstallUpdates && release.Sha256 != null)
                    {
                        if (manual) { OfferUpdate(release); return; }
                        Notify($"È disponibile RadioTray {release.WindowsVersion}",
                               $"Hai la {current}. Clic qui per installarla (RadioTray si riavvia da solo).", ToolTipIcon.Info, force: true);
                        _balloonRelease = release;
                        return;
                    }
                    Notify($"È disponibile RadioTray {release.WindowsVersion}",
                           $"Hai la {current}. Clic qui per aprire la pagina e scaricare lo .zip.", ToolTipIcon.Info, force: true);
                    _balloonUrl = release.PageUrl ?? release.DownloadUrl;
                }
                else if (manual)
                {
                    Notify("RadioTray è aggiornato", $"Hai l'ultima versione per Windows ({current}).", ToolTipIcon.Info, force: true);
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>Numero di versione e pulsante "Aggiorna" nella finestra In riproduzione.</summary>
        private void UpdateNowPlayingVersion()
        {
            if (_nowPlaying == null || _nowPlaying.IsDisposed) return;
            _nowPlaying.SetVersion(Application.ProductVersion.Split('+')[0], _availableRelease?.WindowsVersion, _installing);
        }

        /// <summary>Pulsante "Aggiorna" della finestra: installa dall'app, oppure apre la pagina da cui scaricarla.</summary>
        private void UpdateFromWindow()
        {
            var release = _availableRelease;
            if (release == null || _installing) return;
            if (_settings.InstallUpdates && release.Sha256 != null) OfferUpdate(release);
            else Ui.OpenInBrowser(release.PageUrl ?? release.DownloadUrl);
        }

        /// <summary>Chiede se installare la nuova versione; mai senza un clic.</summary>
        private void OfferUpdate(UpdateCheck.Release release)
        {
            if (_installing) return;
            string current = Application.ProductVersion.Split('+')[0];
            var answer = MessageBox.Show($"È disponibile RadioTray {release.WindowsVersion} (hai la {current}).\n\n" +
                                         "Vuoi installarla ora? RadioTray la scarica, si chiude e si riapre da solo; " +
                                         "stazioni e impostazioni restano.\n\nSì = installa ora, No = più tardi.",
                                         "Aggiornamento di RadioTray", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (answer == DialogResult.Yes) InstallUpdate(release);
        }

        private void InstallUpdate(UpdateCheck.Release release)
        {
            _installing = true;
            _availableRelease = release;
            UpdateNowPlayingVersion();
            Notify("Aggiornamento di RadioTray", $"Scaricamento della versione {release.WindowsVersion}…", ToolTipIcon.Info, force: true);
            Task.Run(async () =>
            {
                byte[] zip = await Updater.DownloadAsync(release).ConfigureAwait(false);
                Updater.Install(zip);
            }).ContinueWith(t =>
            {
                _installing = false;
                UpdateNowPlayingVersion();
                if (t.IsFaulted)
                {
                    string why = t.Exception?.GetBaseException().Message;
                    Log.Write("Aggiornamento non riuscito: " + why);
                    MessageBox.Show("L'aggiornamento non è riuscito:\n\n" + why + "\n\nRadioTray resta alla versione di prima. " +
                                    "Ora si apre la pagina da cui scaricare lo .zip a mano.",
                                    "Aggiornamento di RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Ui.OpenInBrowser(release.PageUrl ?? release.DownloadUrl);
                    return;
                }
                try { Updater.Restart(); }
                catch (Exception e)
                {
                    Log.Write("Riavvio dopo l'aggiornamento non riuscito: " + e.Message);
                    MessageBox.Show("La nuova versione è installata, ma non è partita da sola: chiudi RadioTray e riaprilo.",
                                    "Aggiornamento di RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Quit();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        #endregion

        #region Palinsesto

        private static string SchedulesCache => Path.Combine(AppPaths.Folder, "palinsesti.json");

        private static string BundledSchedules()
        {
            try
            {
                using (var s = typeof(TrayApp).Assembly.GetManifestResourceStream("palinsesti.json"))
                using (var r = new StreamReader(s, Encoding.UTF8))
                    return r.ReadToEnd();
            }
            catch (Exception e)
            {
                Log.Write("Palinsesti già pronti non leggibili: " + e.Message);
                return "";
            }
        }

        /// <summary>I palinsesti già pronti: quelli dell'app uniti all'ultima copia scaricata da GitHub (radio per radio, il più aggiornato).</summary>
        private static List<Shows.Radio> LoadBuiltInSchedules()
        {
            string cached = null;
            try { if (File.Exists(SchedulesCache)) cached = File.ReadAllText(SchedulesCache, Encoding.UTF8); }
            catch (Exception e) { Log.Write("Palinsesti scaricati non leggibili: " + e.Message); }
            return Shows.ParseBuiltIn(Shows.MergeSchedules(BundledSchedules(), cached));
        }

        /// <summary>
        /// Il programma in onda sulla stazione che suona: prima il palinsesto personale, poi quello già pronto
        /// della radio (Radio 24), riconosciuta dall'indirizzo.
        /// </summary>
        private void UpdateCurrentShow(DateTime now)
        {
            Show show = null;
            string nextText = null;
            if (_player.State != PlayerState.Stopped)
            {
                var personal = !_openedUrl && _group != null ? _settings.Shows.Where(s => s.Group == _group && s.Station == _station).ToList() : new List<Show>();
                var radio = Shows.RadioForUrl(BuiltInSchedules, _url);
                show = Shows.OnAir(personal, now);
                if (show == null && radio != null) show = Shows.OnAir(radio.Shows, now);
                if (show == null && !string.IsNullOrEmpty(_serviceProgram))
                    show = new Show { Name = _serviceProgram, Station = _station ?? "", Days = Alarm.EveryDay, BuiltIn = true, Cover = _serviceCover, FromService = true };
                // a seguire: il primo che inizia, dal palinsesto personale e da quello già pronto; per la Rai dal servizio
                var next = Shows.Next(personal, now, out DateTime start);
                if (radio != null)
                {
                    var builtInNext = Shows.Next(radio.Shows, now, out DateTime bStart);
                    if (builtInNext != null && (next == null || bStart < start)) { next = builtInNext; start = bStart; }
                }
                if (next != null) nextText = Shows.DescribeNext(next.Name, start, now);
                else if (_serviceNext != null && _serviceNextStart > now) nextText = Shows.DescribeNext(_serviceNext, _serviceNextStart, now);
            }
            if (nextText != _nextText)
            {
                _nextText = nextText;
                UpdateTooltip();
            }
            if (ReferenceEquals(show, _currentShow) || (show != null && _currentShow != null && show.Name == _currentShow.Name &&
                                                        show.Station == _currentShow.Station && show.Image == _currentShow.Image &&
                                                        show.Cover == _currentShow.Cover)) return;
            _currentShow = show;
            if (show != null) Log.Write($"In onda: {show.Name}" + (show.BuiltIn ? " (palinsesto già pronto)" : ""));
            UpdateTooltip();
            RefreshImage();
        }

        /// <summary>I programmi della stazione in ascolto: palinsesto personale e già pronto.</summary>
        private List<Show> CurrentStationShows()
        {
            var list = new List<Show>();
            if (_station == null) return list;
            if (!_openedUrl && _group != null) list.AddRange(_settings.Shows.Where(s => s.Group == _group && s.Station == _station));
            var radio = _url != null ? Shows.RadioForUrl(BuiltInSchedules, _url) : null;
            if (radio != null) list.AddRange(radio.Shows);
            return list;
        }

        private void ToggleFollow(Show show)
        {
            string key = Shows.FollowKey(show);
            if (!_settings.FollowedShows.Remove(key)) _settings.FollowedShows.Add(key);
            _settings.Save();
            bool on = _settings.FollowedShows.Contains(key);
            Notify(on ? "★ Programma seguito" : "Programma non più seguito",
                   on ? $"{show.Name}: ti avviso {(_settings.ShowAlertMinutes == 0 ? "quando inizia" : $"{_settings.ShowAlertMinutes} minuti prima")}" : show.Name,
                   ToolTipIcon.Info, force: true);
            UpdateNowPlaying();
        }

        /// <summary>"Palinsesto di oggi": i programmi della stazione in ascolto, con la ★ su quelli seguiti.</summary>
        private ToolStripMenuItem TodayMenu()
        {
            var today = Shows.Today(CurrentStationShows(), DateTime.Now);
            if (today.Count == 0) return null;
            var menu = new ToolStripMenuItem("Palinsesto di oggi");
            foreach (var (minute, show) in today)
            {
                var s = show;
                bool followed = _settings.FollowedShows.Contains(Shows.FollowKey(s));
                string text = $"{minute / 60}:{minute % 60:00}   {(followed ? "★ " : "")}{Escape(TrackInfo.Truncate(s.Name, 50))}";
                var replay = EpisodesMenu(s, text);
                if (replay != null)
                {
                    // con il podcast: un sottomenu con Segui e le ultime puntate
                    replay.DropDownItems.Insert(0, Item(followed ? "★ Programma seguito (clic: non seguire più)" : "☆ Segui questo programma", () => ToggleFollow(s)));
                    replay.DropDownItems.Insert(1, new ToolStripSeparator());
                    menu.DropDownItems.Add(replay);
                    continue;
                }
                var it = Item(text, () => ToggleFollow(s));
                it.ToolTipText = followed ? "Clic: non seguire più" : "Clic: segui (avviso prima che inizi)";
                menu.DropDownItems.Add(it);
            }
            return menu;
        }

        /// <summary>
        /// Riascolta: sottomenu con le ultime puntate del podcast del programma (palinsesto già pronto con l'editore su
        /// Apple Podcasts, per ora Radio 24); null se il programma non ha un podcast. Le puntate si scaricano quando si apre.
        /// </summary>
        private ToolStripMenuItem EpisodesMenu(Show show, string text)
        {
            string name = Artwork.PodcastName(show);
            if (name == null) return null;
            return EpisodesMenu(show, text, Artwork.PodcastCacheKey(name, show.Publisher), async () =>
            {
                string json = await ImageCache.GetString(Artwork.PodcastSearchUrl(name), CancellationToken.None);
                string feed = json == null ? null : Podcasts.FeedUrlFromJson(json, name, show.Publisher);
                List<Episode> list = null;
                if (feed != null)
                {
                    try { string xml = await ImageCache.GetString(feed, CancellationToken.None); list = xml == null ? null : Podcasts.EpisodesFromRss(xml); }
                    catch (Exception e) { Log.Write($"Feed di «{name}» non letto: {e.Message}"); }
                }
                if (list == null)
                {
                    // il feed non si legge (rete, certificato…): l'elenco preparato dal sito dei palinsesti
                    string site = await ImageCache.GetString(Podcasts.SiteEpisodesUrl, CancellationToken.None);
                    list = site == null ? null : Podcasts.EpisodesFromSiteJson(site, show.Station, show.Name);
                }
                return (list, list == null ? (feed == null ? (json == null ? "Apple Podcasts non risponde" : "Podcast non trovato") : "Elenco delle puntate non leggibile") : null);
            });
        }

        /// <summary>Riascolta per il programma Rai in onda: le puntate dalla sua pagina di RaiPlay Sound.</summary>
        private ToolStripMenuItem RaiEpisodesMenu(Show show, string path, string text) =>
            EpisodesMenu(show, text, "rai|" + path, async () =>
            {
                string json = await ImageCache.GetString("https://www.raiplaysound.it" + path, CancellationToken.None);
                var list = json == null ? null : Podcasts.EpisodesFromRaiProgramJson(json);
                return (list, json == null ? "RaiPlay Sound non risponde" : list == null ? "Elenco delle puntate non leggibile" : null);
            });

        private ToolStripMenuItem EpisodesMenu(Show show, string text, string key, Func<Task<(List<Episode> list, string problem)>> load)
        {
            var menu = new ToolStripMenuItem(text);
            var loading = Item("Ultime puntate: caricamento…", null, false);
            menu.DropDownItems.Add(loading);
            bool filled = false;
            menu.DropDownOpening += async (sender, e) =>
            {
                if (filled) return;
                filled = true;
                List<Episode> list = null;
                string problem = null;
                if (_episodes.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.at < TimeSpan.FromHours(3)) list = hit.list;
                else
                {
                    try
                    {
                        (list, problem) = await load();
                        if (list != null) _episodes[key] = (DateTime.UtcNow, list);
                    }
                    catch (Exception ex)
                    {
                        Log.Write($"Puntate di «{show.Name}» non scaricate: {ex.Message}");
                        problem = "Puntate non scaricate";
                    }
                }
                int at = menu.DropDownItems.IndexOf(loading);
                menu.DropDownItems.Remove(loading);
                if (list == null || list.Count == 0)
                {
                    filled = list != null;   // dopo un errore si riprova alla prossima apertura
                    menu.DropDownItems.Insert(at, loading);
                    loading.Text = "Ultime puntate: " + (problem ?? "nessuna");
                    return;
                }
                foreach (var ep in list)
                {
                    var episode = ep;
                    double resume = _episodePositions.Get(episode.Url);
                    var it = Item("⟲ " + Escape(TrackInfo.Truncate(Podcasts.Label(episode), 70)) + (resume > 0 ? "  (riprendi da " + Podcasts.Clock(resume) + ")" : ""),
                                  () => PlayEpisode(show, episode));
                    it.ToolTipText = resume > 0 ? "Riprende da dove eri arrivato" : "Ascolta questa puntata";
                    menu.DropDownItems.Insert(at++, it);
                }
            };
            return menu;
        }

        /// <summary>Ascolta una puntata: come una stazione fuori elenco, ma si ferma quando finisce.</summary>
        private void PlayEpisode(Show show, Episode episode)
        {
            _group = null;
            _station = show.Name + (episode.Date != null ? " · " + episode.Date.Value.ToLocalTime().ToString("d MMM", new System.Globalization.CultureInfo("it-IT")).Replace(".", "") : "");
            _url = episode.Url;
            _direct = !episode.Url.Contains("relinker");   // le puntate Rai passano dal relinker, come le dirette
            _episodeStart = _episodePositions.Get(episode.Url);
            _notifications = false;
            _mirrors = new List<string>();
            _image = episode.Image ?? show.Cover;
            _openedUrl = true;
            _episode = episode;
            Log.Write($"Riascolto «{episode.Title}»");
            Play();
        }

        #region Serie TV (dal sito delle serie TV e da RaiPlay)

        private void SaveSeriesState(bool important)
        {
            try { Ui.WriteText(AppPaths.Series, _seriesState.ToJson()); }
            catch (Exception e) { Log.Write("Stato delle serie non salvato: " + e.Message); }
            if (important && SyncEnabled && _nextSync > DateTime.Now.AddSeconds(10)) _nextSync = DateTime.Now.AddSeconds(10);
        }

        private Dictionary<string, object> SeriesKnown()
        {
            if (_seriesKnown != null) return _seriesKnown;
            try { _seriesKnown = Json.Parse(ReadText(SeriesKnownPath) ?? "{}") as Dictionary<string, object>; } catch (Json.JsonException) { }
            _seriesKnown = _seriesKnown ?? new Dictionary<string, object>();
            foreach (var k in new[] { "known" }) if (!(_seriesKnown.TryGetValue(k, out var v) && v is Dictionary<string, object>)) _seriesKnown[k] = new Dictionary<string, object>();
            foreach (var k in new[] { "checked", "notified" }) if (!(_seriesKnown.TryGetValue(k, out var v) && v is List<object>)) _seriesKnown[k] = new List<object>();
            return _seriesKnown;
        }

        /// <summary>Uscito da poco (dopo il primo controllo della serie su questo computer) e non ancora visto.</summary>
        private bool SeriesIsNew(SeriesEpisode e)
        {
            var known = (Dictionary<string, object>)SeriesKnown()["known"];
            return !_seriesState.IsSeen(e.Id) && known.TryGetValue(e.Id, out var t) && t is double ms && ms > 0
                   && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ms < 30L * 86400000;
        }

        private static async Task<string> GetText(string url, int seconds)
        {
            using (var r = await Net.GetHeadersAsync(new Uri(url), false, TimeSpan.FromSeconds(seconds), CancellationToken.None).ConfigureAwait(false))
            {
                if (!r.IsSuccessStatusCode) throw new NetException($"HTTP {(int)r.StatusCode}");
                return await r.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Catalogo (al massimo ogni 6 ore) ed episodi delle serie seguite da RaiPlay; con notify, una notifica per gli
        /// episodi comparsi dopo il controllo precedente.
        /// </summary>
        private void LoadSeries(bool notify = true)
        {
            if (_seriesLoading) return;
            var followed = _seriesState.Followed.ToList();
            if (followed.Count == 0 && _seriesTitles != null) return;
            _seriesLoading = true;
            bool needCatalog = _seriesTitles == null || DateTime.UtcNow - _seriesCatalogAt > TimeSpan.FromHours(6);
            var titlesBefore = _seriesTitles;
            Task.Run(async () =>
            {
                var titles = needCatalog ? SeriesLibrary.ParseCatalog(await GetText(SeriesLibrary.CatalogUrl, 30).ConfigureAwait(false)) ?? titlesBefore : titlesBefore;
                var episodes = new Dictionary<string, List<SeriesEpisode>>();
                string problem = null;
                foreach (var id in followed)
                {
                    if (titles == null || !titles.TryGetValue(id, out var t)) continue;
                    var list = new List<SeriesEpisode>();
                    foreach (var path in t.SetPaths)
                    {
                        try { list.AddRange(SeriesLibrary.ParseSet(await GetText(SeriesLibrary.RaiPlay + path, 20).ConfigureAwait(false), id) ?? new List<SeriesEpisode>()); }
                        catch (Exception e) { problem = e.Message; }
                    }
                    if (list.Count > 0) episodes[id] = list;
                }
                return (titles, episodes, problem);
            }).ContinueWith(task =>
            {
                _seriesLoading = false;
                if (task.IsFaulted) { Log.Write("Serie TV: catalogo non scaricato: " + task.Exception?.GetBaseException().Message); return; }
                var (titles, episodes, problem) = task.Result;
                if (problem != null) Log.Write("Serie TV: RaiPlay non risponde per qualche stagione: " + problem);
                if (titles != null && needCatalog) { _seriesTitles = titles; _seriesCatalogAt = DateTime.UtcNow; }
                _seriesCheckedAt = DateTime.UtcNow;
                var data = SeriesKnown();
                var known = (Dictionary<string, object>)data["known"];
                var checkedIds = (List<object>)data["checked"];
                var notified = (List<object>)data["notified"];
                double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var fresh = new List<SeriesEpisode>();
                foreach (var kv in episodes)
                {
                    _seriesEpisodes[kv.Key] = kv.Value;
                    bool firstTime = !checkedIds.Contains(kv.Key);
                    foreach (var e in kv.Value) if (!known.ContainsKey(e.Id)) known[e.Id] = firstTime ? 0.0 : now;
                    if (firstTime) checkedIds.Add(kv.Key);
                    fresh.AddRange(kv.Value.Where(SeriesIsNew).Where(e => !notified.Contains(e.Id)));
                }
                foreach (var e in fresh) notified.Add(e.Id);
                if (notified.Count > 500) notified.RemoveRange(0, notified.Count - 500);
                try { Ui.WriteText(SeriesKnownPath, Json.Write(data)); } catch (Exception e) { Log.Write("Episodi noti non salvati: " + e.Message); }
                if (!notify || fresh.Count == 0) return;
                var first = fresh[0];
                string name = _seriesTitles != null && _seriesTitles.TryGetValue(first.TitleId, out var st) ? st.Title : "Serie TV";
                Notify(fresh.Count == 1 ? "Nuovo episodio: " + name : $"{fresh.Count} episodi nuovi delle serie che segui",
                       fresh.Count == 1 ? first.Label + " (clic: guardalo su RaiPlay)" : string.Join(", ", fresh.Take(3).Select(e => e.Label)), ToolTipIcon.Info, force: true);
                _balloonUrl = fresh.Count == 1 ? first.Url : SeriesLibrary.SiteUrl;
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        /// <summary>📺 Serie TV: nuovi episodi e un sottomenu per ogni serie seguita (si seguono sul sito delle serie TV).</summary>
        private ToolStripMenuItem SeriesMenu()
        {
            var menu = new ToolStripMenuItem("📺 Serie TV");
            menu.DropDownItems.Add(Item("Caricamento…", null, false));
            menu.DropDownOpening += (s, e) =>
            {
                if (_seriesTitles == null || DateTime.UtcNow - _seriesCheckedAt > TimeSpan.FromMinutes(30)) LoadSeries(false);
                FillSeriesMenu(menu);
            };
            return menu;
        }

        private void FillSeriesMenu(ToolStripMenuItem menu)
        {
            menu.DropDownItems.Clear();
            var followed = _seriesState.Followed.Where(id => _seriesTitles != null && _seriesTitles.ContainsKey(id)).ToList();
            if (_seriesTitles == null)
                menu.DropDownItems.Add(Item(_seriesLoading ? "Caricamento… (riapri il menu tra poco)" : "Catalogo non scaricato (riprova tra poco)", null, false));
            else if (followed.Count == 0)
                menu.DropDownItems.Add(Item("Non segui ancora niente: premi «+ Segui» sul sito", null, false));
            else
            {
                var fresh = followed.Where(_seriesEpisodes.ContainsKey).SelectMany(id => _seriesEpisodes[id]).Where(SeriesIsNew).ToList();
                if (fresh.Count > 0)
                {
                    menu.DropDownItems.Add(Item($"Nuovi episodi ({fresh.Count})", null, false));
                    foreach (var e in fresh.Take(15)) menu.DropDownItems.Add(SeriesEpisodeItem(e, true));
                    menu.DropDownItems.Add(new ToolStripSeparator());
                }
                foreach (var id in followed)
                {
                    var t = _seriesTitles[id];
                    _seriesEpisodes.TryGetValue(id, out var eps);
                    eps = eps ?? new List<SeriesEpisode>();
                    int seen = eps.Count(e => _seriesState.IsSeen(e.Id));
                    var sub = new ToolStripMenuItem(Escape(t.Title) + (eps.Count > 0 ? $"   (visti {seen} di {eps.Count})" : ""));
                    var next = SeriesLibrary.Next(t, eps, _seriesState);
                    if (eps.Count == 0) sub.DropDownItems.Add(Item(_seriesLoading ? "Caricamento…" : "Episodi non letti da RaiPlay", null, false));
                    else if (next == null) sub.DropDownItems.Add(Item("✓ Hai visto tutto quello che c'è su RaiPlay", null, false));
                    else
                    {
                        sub.DropDownItems.Add(Item(t.Kind == "serie" ? "Prossimo episodio" : "Ultima puntata da vedere", null, false));
                        sub.DropDownItems.Add(SeriesEpisodeItem(next, false));
                        // gli altri episodi della stessa stagione (per le serie) o le ultime puntate (per i programmi)
                        var around = t.Kind == "serie" ? eps.Where(e => e.Season == next.Season).ToList() : eps.Take(15).ToList();
                        if (around.Count > 1)
                        {
                            sub.DropDownItems.Add(new ToolStripSeparator());
                            foreach (var e in around.Take(30)) sub.DropDownItems.Add(SeriesEpisodeItem(e, false));
                        }
                    }
                    sub.DropDownItems.Add(new ToolStripSeparator());
                    string page = SeriesLibrary.SiteUrl + "#t=" + Uri.EscapeDataString(id);
                    sub.DropDownItems.Add(Item("Scheda sul sito delle serie TV", () => Ui.OpenInBrowser(page)));
                    menu.DropDownItems.Add(sub);
                }
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            var site = Item("Apri il sito delle serie TV", () => Ui.OpenInBrowser(SeriesLibrary.SiteUrl));
            site.ToolTipText = "Catalogo delle serie italiane e dei programmi di RaiPlay: «+ Segui» per averli qui";
            menu.DropDownItems.Add(site);
        }

        /// <summary>Un episodio: sottomenu con "Guarda su RaiPlay" e "Segna come visto".</summary>
        private ToolStripMenuItem SeriesEpisodeItem(SeriesEpisode e, bool withTitle)
        {
            string name = withTitle && _seriesTitles != null && _seriesTitles.TryGetValue(e.TitleId, out var t) ? t.Title + " · " : "";
            bool seen = _seriesState.IsSeen(e.Id);
            string mark = seen ? "✓ " : SeriesIsNew(e) ? "● " : "";
            var item = new ToolStripMenuItem(Escape(TrackInfo.Truncate(mark + name + e.Label, 80)) + (e.Duration.Length > 0 ? "  (" + e.Duration + ")" : ""));
            string url = e.Url, id = e.Id;
            item.DropDownItems.Add(Item("▶ Guarda su RaiPlay", () => Ui.OpenInBrowser(url)));
            item.DropDownItems.Add(Item(seen ? "↺ Segna da vedere" : "✓ Segna come visto", () =>
            {
                _seriesState.SetSeen(id, !_seriesState.IsSeen(id), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                SaveSeriesState(true);
            }));
            return item;
        }

        #endregion

        #region Podcast (dal sito dei podcast)

        private void SavePodcastState(bool important)
        {
            try { Ui.WriteText(AppPaths.Podcasts, _podcastState.ToJson()); }
            catch (Exception e) { Log.Write("Stato dei podcast non salvato: " + e.Message); }
            // coda e ascoltate arrivano presto sul sito; le posizioni con la sincronizzazione normale (ogni 5 minuti)
            if (important && SyncEnabled && _nextSync > DateTime.Now.AddSeconds(10)) _nextSync = DateTime.Now.AddSeconds(10);
        }

        /// <summary>Scarica l'elenco delle puntate dal sito (al massimo una volta ogni ora).</summary>
        private Task LoadPodcasts(bool force = false)
        {
            if (!force && _podcastShows != null && DateTime.UtcNow - _podcastsLoadedAt < TimeSpan.FromHours(1)) return Task.CompletedTask;
            if (_podcastsLoading != null) return _podcastsLoading;
            var added = PodcastLibrary.AddedShows(_podcastState);
            long addedAt = _podcastState.AddedAt;
            _podcastsLoading = Task.Run(async () =>
            {
                List<PodcastShow> shows;
                using (var r = await Net.GetHeadersAsync(new Uri(PodcastLibrary.EpisodesUrl), false, TimeSpan.FromSeconds(30), CancellationToken.None).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) throw new NetException($"il sito risponde HTTP {(int)r.StatusCode}");
                    shows = PodcastLibrary.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
                if (shows == null) return null;
                // i podcast aggiunti dal sito con Scopri: puntate da Apple Podcasts o da Spreaker, come fa il sito
                foreach (var (show, source, remoteId) in added)
                {
                    try
                    {
                        using (var r = await Net.GetHeadersAsync(new Uri(PodcastLibrary.AddedEpisodesUrl(source, remoteId)), false, TimeSpan.FromSeconds(20), CancellationToken.None).ConfigureAwait(false))
                        {
                            if (!r.IsSuccessStatusCode) continue;
                            string json = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                            show.Episodes = (source == "apple" ? PodcastLibrary.EpisodesFromApple(json, show) : PodcastLibrary.EpisodesFromSpreaker(json, show)) ?? new List<Episode>();
                        }
                    }
                    catch (Exception e) { Log.Write($"Puntate di «{show.Title}» non scaricate: {e.Message}"); }
                    shows.Add(show);
                }
                return shows;
            }).ContinueWith(t =>
            {
                _podcastsLoading = null;
                if (t.IsFaulted || t.Result == null) { Log.Write("Elenco dei podcast non scaricato: " + (t.Exception?.GetBaseException().Message ?? "file non leggibile")); return; }
                _podcastShows = t.Result;
                _podcastsLoadedAt = DateTime.UtcNow;
                _podcastsAddedAt = addedAt;
            }, TaskScheduler.FromCurrentSynchronizationContext());
            return _podcastsLoading;
        }

        /// <summary>🎧 Podcast: da ascoltare (la coda), nuove puntate, un sottomenu per podcast; tutto dal sito dei podcast.</summary>
        private ToolStripMenuItem PodcastsMenu()
        {
            var menu = new ToolStripMenuItem("🎧 Podcast");
            menu.DropDownItems.Add(Item("Caricamento…", null, false));
            menu.DropDownOpening += async (s, e) =>
            {
                if (_podcastShows == null || DateTime.UtcNow - _podcastsLoadedAt > TimeSpan.FromHours(1)) await LoadPodcasts();
                FillPodcastsMenu(menu);
            };
            return menu;
        }

        private void FillPodcastsMenu(ToolStripMenuItem menu)
        {
            menu.DropDownItems.Clear();
            var now = DateTime.UtcNow;
            if (_podcastShows == null)
            {
                menu.DropDownItems.Add(Item("Elenco non scaricato (riprova tra poco)", null, false));
                menu.DropDownItems.Add(Item("Apri il sito dei podcast", () => Ui.OpenInBrowser(PodcastLibrary.SiteUrl)));
                return;
            }
            var queue = _podcastState.Queue.Select(id => PodcastLibrary.Find(_podcastShows, id)).Where(x => x != null).ToList();
            if (queue.Count > 0)
            {
                menu.DropDownItems.Add(Item($"Da ascoltare ({queue.Count})", null, false));
                foreach (var ep in queue) menu.DropDownItems.Add(PodcastEpisodeItem(ep, true, now));
                menu.DropDownItems.Add(new ToolStripSeparator());
            }
            menu.DropDownItems.Add(Item("Nuove puntate", null, false));
            foreach (var ep in PodcastLibrary.Latest(_podcastShows, _podcastState, 12).Where(x => !_podcastState.InQueue(x.Id)))
                menu.DropDownItems.Add(PodcastEpisodeItem(ep, true, now));
            menu.DropDownItems.Add(new ToolStripSeparator());
            bool addedHeader = false;
            foreach (var show in _podcastShows.Where(x => x.Episodes.Count > 0))
            {
                if (show.Added && !addedHeader)
                {
                    addedHeader = true;
                    menu.DropDownItems.Add(new ToolStripSeparator());
                    menu.DropDownItems.Add(Item("Aggiunti dal sito (Scopri)", null, false));
                }
                int fresh = show.Episodes.Count(x => PodcastLibrary.IsNew(x, _podcastState, now));
                var sub = new ToolStripMenuItem(Escape(show.Title) + (fresh > 0 ? $"  ● {fresh}" : ""));
                foreach (var ep in show.Episodes.Take(15)) sub.DropDownItems.Add(PodcastEpisodeItem(ep, false, now));
                if (show.Site != null) { string site = show.Site; sub.DropDownItems.Add(new ToolStripSeparator()); sub.DropDownItems.Add(Item("Sito del podcast", () => Ui.OpenInBrowser(site))); }
                menu.DropDownItems.Add(sub);
            }
            menu.DropDownItems.Add(new ToolStripSeparator());
            var site2 = Item("Apri il sito dei podcast", () => Ui.OpenInBrowser(PodcastLibrary.SiteUrl));
            site2.ToolTipText = "Note delle puntate, traduzione, ricerca e nuovi podcast, nel browser";
            menu.DropDownItems.Add(site2);
        }

        private ToolStripMenuItem PodcastEpisodeItem(Episode ep, bool withPodcast, DateTime now)
        {
            var it = Item(Escape(TrackInfo.Truncate(PodcastLibrary.Label(ep, _podcastState, now, withPodcast), 90)), () => PlayPodcastEpisode(ep));
            it.Checked = _episode != null && _episode.Id == ep.Id;
            it.ToolTipText = ep.Duration > 0 ? "Durata " + Podcasts.Clock(ep.Duration) : null;
            return it;
        }

        /// <summary>Ascolta una puntata di un podcast (da dove eri arrivato, anche sul sito).</summary>
        private void PlayPodcastEpisode(Episode ep)
        {
            if (_episode != null) SaveEpisodePosition(true);
            _group = null;
            _station = ep.Podcast + (ep.Date != null ? " · " + ep.Date.Value.ToLocalTime().ToString("d MMM", new System.Globalization.CultureInfo("it-IT")).Replace(".", "") : "");
            _url = ep.Url;
            _direct = true;
            _episodeStart = _podcastState.Position(ep.Id);
            _notifications = false;
            _mirrors = new List<string>();
            _image = ep.Image ?? ep.PodcastImage;
            _openedUrl = true;
            _episode = ep;
            if (_podcastState.IsDone(ep.Id)) { _podcastState.MarkNotDone(ep.Id, PodcastState.Now()); _episodeStart = 0; }
            Log.Write($"Podcast: «{ep.Podcast}» – «{ep.Title}»" + (_episodeStart > 0 ? " da " + Podcasts.Clock(_episodeStart) : ""));
            Play();
        }

        /// <summary>Fine della puntata: ascoltata; parte la successiva della coda, se c'è.</summary>
        private void PodcastEpisodeFinished()
        {
            string id = _episode.Id;
            string nextId = _podcastState.NextInQueue(id);
            _podcastState.MarkDone(id, PodcastState.Now());
            _episodeStart = 0;
            SavePodcastState(true);
            var next = nextId != null ? PodcastLibrary.Find(_podcastShows, nextId) : null;
            if (next == null) { Notify("Puntata finita", _station ?? "", ToolTipIcon.Info); return; }
            Notify("Prossima puntata della coda", next.Podcast + " · " + next.Title, ToolTipIcon.Info);
            PlayPodcastEpisode(next);
        }

        #endregion

        /// <summary>"Programmi seguiti": un clic smette di seguire.</summary>
        private ToolStripMenuItem FollowedMenu()
        {
            var menu = new ToolStripMenuItem($"Programmi seguiti ({_settings.FollowedShows.Count})");
            if (_settings.FollowedShows.Count == 0)
            {
                menu.DropDownItems.Add(Item("Nessuno: segui un programma dal Palinsesto di oggi", null, false));
                return menu;
            }
            foreach (var key in _settings.FollowedShows.OrderBy(Shows.FollowLabel, StringComparer.CurrentCultureIgnoreCase))
            {
                string k = key;
                var show = BuiltInSchedules.SelectMany(r => r.Shows).FirstOrDefault(x => Shows.FollowKey(x) == k);
                var replay = show != null ? EpisodesMenu(show, "★ " + Escape(Shows.FollowLabel(k))) : null;
                if (replay != null)
                {
                    replay.DropDownItems.Insert(0, Item("Non seguire più", () => { _settings.FollowedShows.Remove(k); _settings.Save(); }));
                    replay.DropDownItems.Insert(1, new ToolStripSeparator());
                    menu.DropDownItems.Add(replay);
                    continue;
                }
                var it = Item("★ " + Escape(Shows.FollowLabel(k)), () => { _settings.FollowedShows.Remove(k); _settings.Save(); });
                it.ToolTipText = "Clic: non seguire più";
                menu.DropDownItems.Add(it);
            }
            return menu;
        }

        /// <summary>Avviso dei programmi seguiti, qualche minuto prima che inizino (non se stai già ascoltando quella radio).</summary>
        private void CheckFollowedShows(DateTime now)
        {
            if (_settings.FollowedShows.Count == 0) return;
            var all = _settings.Shows.Concat(BuiltInSchedules.SelectMany(r => r.Shows));
            foreach (var (show, start) in Shows.DueAlerts(all, _settings.FollowedShows, now, _settings.ShowAlertMinutes))
            {
                string alertKey = Shows.FollowKey(show) + "\n" + start.Ticks;
                if (!_showAlerts.Add(alertKey)) continue;
                var radio = show.BuiltIn ? BuiltInSchedules.FirstOrDefault(r => r.Shows.Contains(show)) : null;
                (string group, Station station) target = default;
                if (radio != null)
                    target = AllStations().Where(x => Shows.RadioForUrl(BuiltInSchedules, x.station.Url) == radio)
                                          .Select(x => (x.group.Name, x.station)).FirstOrDefault();
                else if (_bookmarks.StationNamed(show.Station, show.Group) is Station st)
                    target = (show.Group, st);
                bool listening = _player.State != PlayerState.Stopped &&
                                 (radio != null ? _url != null && Shows.RadioForUrl(BuiltInSchedules, _url) == radio
                                                : !_openedUrl && _group == show.Group && _station == show.Station);
                if (listening) continue;
                Log.Write($"Avviso del programma seguito: {show.Name} alle {start:HH:mm}");
                string text = Shows.DescribeAlert(show.Station, start, now) + (target.station != null ? "\n(clic qui: ascolta)" : "");
                Notify("🎙 " + show.Name, text, ToolTipIcon.Info, force: true);
                if (target.station != null) _balloonListen = () => PlayStation(target.group, target.station);
            }
        }

        private void ShowShows()
        {
            if (_showsWindow != null && !_showsWindow.IsDisposed) { Ui.Bring(_showsWindow); return; }
            string note = BuiltInSchedules.Count > 0
                ? "Per " + string.Join(", ", BuiltInSchedules.Select(r => r.Name)) + " c'è già il palinsesto pronto: quello personale ha la precedenza."
                : "";
            _showsWindow = new ShowsWindow(_settings.Shows, () => AllStations().Select(x => (x.group.Name, x.station.Name)).ToList(), shows =>
            {
                _settings.Shows = shows;
                _settings.Save();
                _currentShow = null;
                UpdateCurrentShow(DateTime.Now);
            }, note);
            Ui.Bring(_showsWindow);
        }

        #endregion

        #region Backup

        private Backup CurrentBackup()
        {
            var b = new Backup
            {
                AppVersion = "Windows " + Application.ProductVersion.Split('+')[0],
                Created = DateTime.UtcNow,
                Favorites = _favorites,
                History = _history,
            };
            try
            {
                if (File.Exists(AppPaths.Bookmarks) && Json.Parse(File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8)) is List<object> l) b.Bookmarks = l;
            }
            catch (Exception e) { Log.Write("Stazioni non incluse nel backup: " + e.Message); }
            // le impostazioni con i nomi della versione per Mac
            b.Settings[Backup.KeyVolume] = _settings.Volume;
            b.Settings[Backup.KeyNotifications] = _settings.Notifications;
            if (_settings.LastGroup != null) b.Settings[Backup.KeyLastGroup] = _settings.LastGroup;
            if (_settings.LastStation != null) b.Settings[Backup.KeyLastStation] = _settings.LastStation;
            if (_settings.LastOpenedUrl != null) b.Settings[Backup.KeyLastUrl] = _settings.LastOpenedUrl;
            b.Settings[Backup.KeySwapped] = _settings.SwappedStations.Cast<object>().ToList();
            b.Settings[Backup.KeyIgnored] = _settings.IgnoredTitleStations.Cast<object>().ToList();
            b.Settings["hot-keys"] = _settings.HotKeys;
            b.Settings["shows"] = _settings.Shows.Select(Shows.ShowToJson).Cast<object>().ToList();
            b.Settings["followed-shows"] = _settings.FollowedShows.Cast<object>().ToList();
            b.Settings["show-alert-minutes"] = _settings.ShowAlertMinutes;
            b.Settings["alarm-enabled"] = _settings.AlarmEnabled;
            b.Settings["alarm-minutes"] = _settings.AlarmMinutes;
            b.Settings["alarm-days"] = _settings.AlarmDays;
            if (_settings.AlarmGroup != null) b.Settings["alarm-group"] = _settings.AlarmGroup;
            if (_settings.AlarmStation != null) b.Settings["alarm-station"] = _settings.AlarmStation;
            b.Settings["alarm-fade-in"] = _settings.AlarmFadeIn;
            return b;
        }

        /// <summary>Una stazione, un gruppo o tutte le stazioni in una playlist .m3u o .pls (per VLC, per un collega…).</summary>
        private void ExportPlaylist()
        {
            const string all = "Tutte le stazioni";
            var choices = new List<string>();
            string playing = _station != null && _url != null ? $"Solo la stazione in ascolto: {_station}" : null;
            if (playing != null) choices.Add(playing);
            choices.Add(all);
            foreach (var g in _bookmarks.Groups.Where(g => g.Stations.Count > 0)) choices.Add("Gruppo: " + (g.IsRoot ? "senza gruppo" : g.Name));
            var r = Ui.AskFields("Esporta come playlist", "Avanti…", new[] { ("Cosa esportare:", choices[0], choices.ToArray()) });
            if (r == null) return;
            var stations = new List<KeyValuePair<string, string>>();
            string fileName;
            if (r[0] == playing)
            {
                stations.Add(new KeyValuePair<string, string>(_station, _url));
                fileName = _station;
            }
            else
            {
                var group = _bookmarks.Groups.FirstOrDefault(g => "Gruppo: " + (g.IsRoot ? "senza gruppo" : g.Name) == r[0]);
                if (group == null && r[0] != all) return;
                foreach (var g in group != null ? new[] { group } : _bookmarks.Groups.ToArray())
                    foreach (var s in g.Stations) stations.Add(new KeyValuePair<string, string>(s.Name, s.Url));
                fileName = (group == null ? null : group.IsRoot ? "Senza gruppo" : group.Name) ?? "Stazioni di RadioTray";
            }
            if (stations.Count == 0) return;
            foreach (char c in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(c, ' ');
            using (var dialog = new SaveFileDialog
            {
                Title = "Esporta come playlist",
                Filter = "Playlist M3U (*.m3u)|*.m3u|Playlist PLS (*.pls)|*.pls",
                FileName = fileName.Trim() + ".m3u",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                bool pls = dialog.FilterIndex == 2 || dialog.FileName.EndsWith(".pls", StringComparison.OrdinalIgnoreCase);
                try
                {
                    File.WriteAllText(dialog.FileName, pls ? PlaylistParser.ToPls(stations) : PlaylistParser.ToM3u(stations), new UTF8Encoding(false));
                    Log.Write($"Playlist esportata in {dialog.FileName}: {stations.Count} stazioni");
                    Notify("Playlist salvata", $"{stations.Count} {(stations.Count == 1 ? "stazione" : "stazioni")} in {Path.GetFileName(dialog.FileName)}", ToolTipIcon.Info, force: true);
                }
                catch (Exception e)
                {
                    MessageBox.Show("Impossibile salvare la playlist:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ExportBackup()
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "Esporta backup di RadioTray",
                Filter = "Backup di RadioTray (*.json)|*.json",
                FileName = "RadioTray-backup.json",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                try
                {
                    var b = CurrentBackup();
                    File.WriteAllText(dialog.FileName, b.ToJson(), new UTF8Encoding(false));
                    Log.Write("Backup esportato in " + dialog.FileName);
                    MessageBox.Show($"Backup salvato:\n{dialog.FileName}\n\n{b.StationCount} stazioni, {b.Favorites.Tracks.Count} brani preferiti, " +
                                    $"{b.History.Tracks.Count} ascoltati di recente.\n\nSi può importare anche in RadioTray per Mac (Preferenze > Backup).",
                                    "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception e)
                {
                    MessageBox.Show("Impossibile salvare il backup:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        /// <summary>Importa un backup (del Mac o di Windows): aggiunge ciò che manca, non cancella niente.</summary>
        private void ImportBackup()
        {
            string path;
            using (var dialog = new OpenFileDialog
            {
                Title = "Importa backup di RadioTray",
                Filter = "Backup di RadioTray (*.json)|*.json|Tutti i file (*.*)|*.*",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                path = dialog.FileName;
            }
            Backup b;
            try { b = Backup.Parse(File.ReadAllText(path, Encoding.UTF8), out string error); if (b == null) throw new InvalidDataException(error); }
            catch (Exception e)
            {
                MessageBox.Show("Impossibile importare il backup:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string from = (b.AppVersion != null ? $"RadioTray {b.AppVersion}" : "RadioTray") + (b.Created.HasValue ? $" del {b.Created.Value.ToLocalTime():dd/MM/yyyy HH:mm}" : "");
            if (MessageBox.Show($"Backup di {from}:\n{b.StationCount} stazioni, {b.Favorites.Tracks.Count} brani preferiti, {b.History.Tracks.Count} ascoltati di recente.\n\n" +
                                "Le stazioni e i brani che mancano vengono aggiunti; quelli che hai già restano come sono. Importare?",
                                "Importa backup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            int stations = 0;
            if (b.Bookmarks != null)
            {
                try
                {
                    EnsureBookmarksFile();
                    var doc = BookmarksDocument.Parse(File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8), out string error) ?? BookmarksDocument.Empty();
                    var extra = Bookmarks.Parse(Json.Write(b.Bookmarks), out _);
                    stations = doc.Merge(extra);
                    if (stations > 0)
                    {
                        string saveError = SaveBookmarks(doc.ToJson());
                        if (saveError != null) throw new InvalidOperationException(saveError);
                    }
                }
                catch (Exception e)
                {
                    MessageBox.Show("Le stazioni non sono state importate:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    stations = 0;
                }
            }
            int favorites = _favorites.Merge(b.Favorites);
            if (favorites > 0) SaveFavorites();
            int history = _history.Merge(b.History);
            while (_history.Tracks.Count > HistoryLimit) _history.Remove(new[] { _history.Tracks[0] });
            if (history > 0) SaveHistory();
            int shows = 0;
            if (b.Settings.TryGetValue("shows", out var showsValue))
            {
                foreach (var sh in Shows.ShowsFromJson(showsValue))
                {
                    if (_settings.Shows.Any(x => x.Name == sh.Name && x.Group == sh.Group && x.Station == sh.Station)) continue;
                    if (!string.IsNullOrEmpty(sh.Image) && !File.Exists(sh.Image)) sh.Image = null;   // foto rimasta sull'altro computer
                    _settings.Shows.Add(sh);
                    shows++;
                }
            }
            foreach (var k in b.SettingStrings(Backup.KeySwapped)) if (!_settings.SwappedStations.Contains(k)) _settings.SwappedStations.Add(k);
            foreach (var k in b.SettingStrings("followed-shows")) if (!_settings.FollowedShows.Contains(k)) _settings.FollowedShows.Add(k);
            foreach (var k in b.SettingStrings(Backup.KeyIgnored)) if (!_settings.IgnoredTitleStations.Contains(k)) _settings.IgnoredTitleStations.Add(k);
            _settings.Save();
            Log.Write($"Backup importato da {path}: {stations} stazioni, {favorites} preferiti, {history} ascoltati, {shows} programmi");
            MessageBox.Show($"Importati: {stations} stazioni nuove, {favorites} brani preferiti nuovi, {history} ascoltati di recente, {shows} programmi del palinsesto.",
                            "Importa backup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        #endregion

        private void CopyTrack()
        {
            try
            {
                Clipboard.SetText(_track.Text);
                Notify("Copiato negli appunti", _track.Text, ToolTipIcon.Info, force: true);
            }
            catch (Exception e)
            {
                Log.Write("Appunti non disponibili: " + e.Message);
            }
        }

        private TextWindow _editor, _logWindow;

        private static void Bring(Form f)
        {
            if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
            f.Show();
            f.Activate();
        }

        /// <summary>Editor interno di bookmarks.json: niente programmi esterni (la politica dell'ufficio può bloccarli).</summary>
        private void EditBookmarks()
        {
            if (_editor != null && !_editor.IsDisposed) { Bring(_editor); return; }
            string text;
            try
            {
                EnsureBookmarksFile();
                text = File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8);
            }
            catch (Exception e)
            {
                MessageBox.Show("Impossibile leggere il file delle stazioni:\n" + e.Message, "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _editor = new TextWindow("Stazioni - RadioTray", text, edited => SaveBookmarks(BookmarksSync.MergeEdited(text, edited, CurrentBookmarks())),
                                     "Formato: [ { \"group\": \"Nome\", \"stations\": [ { \"name\": \"…\", \"url\": \"…\" } ] } ]   Ctrl+S salva");
            Bring(_editor);
        }

        /// <summary>Salva solo se il testo è un elenco di stazioni valido; tiene una copia della versione precedente.</summary>
        private string SaveBookmarks(string text)
        {
            if (Bookmarks.Parse(text, out string error) == null) return error;
            try
            {
                if (File.Exists(AppPaths.Bookmarks)) File.Copy(AppPaths.Bookmarks, AppPaths.Bookmarks + ".bak", true);
                File.WriteAllText(AppPaths.Bookmarks, text, new UTF8Encoding(false));
            }
            catch (Exception e)
            {
                return "Impossibile salvare: " + e.Message;
            }
            Log.Write("Stazioni modificate dall'editor interno");
            LoadBookmarks(false);
            return null;
        }

        private void ShowLog()
        {
            string text;
            try
            {
                using (var f = new FileStream(AppPaths.LogFile, FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var r = new StreamReader(f, Encoding.UTF8))
                    text = r.ReadToEnd();
            }
            catch (Exception e)
            {
                text = "Impossibile leggere il registro: " + e.Message;
            }
            if (_logWindow != null && !_logWindow.IsDisposed) _logWindow.SetText(text);
            else _logWindow = new TextWindow("Registro - RadioTray", text, null, AppPaths.LogFile);
            Bring(_logWindow);
        }

        private static void OpenFolder(string path)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            catch (Exception e)
            {
                Log.Write("Impossibile aprire la cartella: " + e.Message);
                try { Clipboard.SetText(path); } catch (Exception) { }
                MessageBox.Show("Windows non permette di aprire la cartella da qui (" + e.Message + ").\n\n" +
                                "Il percorso è stato copiato negli appunti: incollalo nella barra degli indirizzi di Esplora file.\n\n" + path,
                                "RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void About()
        {
            string version = Application.ProductVersion;
            int plus = version.IndexOf('+');
            if (plus >= 0) version = version.Substring(0, plus);
            MessageBox.Show($"RadioTray {version} per Windows\n" +
                            "Radio via Internet nell'area di notifica, ispirato a Radiotray-NG.\n\n" +
                            $"Stazioni: {AppPaths.Bookmarks}\n" +
                            $"Registro: {AppPaths.LogFile}\n\n" +
                            "Il file delle stazioni è lo stesso della versione per Mac.\n" +
                            "Licenza GPL-3.0.",
                            "Informazioni su RadioTray", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        #endregion

        #region Diagnostica

        /// <summary>Prova la rete attraverso il proxy e mostra (e copia negli appunti) un rapporto da girare a chi aiuta.</summary>
        private void Diagnose()
        {
            _diagnosing = true;
            string current = _url;
            Notify("Diagnostica di rete", "Prova in corso, ci vogliono pochi secondi…", ToolTipIcon.Info, force: true);
            Task.Run(async () =>
            {
                var sb = new StringBuilder();
                sb.AppendLine($"RadioTray {Application.ProductVersion} - {Environment.OSVersion} - .NET {Environment.Version} - {DateTime.Now:yyyy-MM-dd HH:mm}");
                var urls = new List<string>();
                if (current != null) urls.Add(current);
                urls.Add("https://ice1.somafm.com/groovesalad-128-mp3");
                urls.Add("http://icecast.unitedradio.it/Radio105.mp3");
                foreach (var u in urls.Distinct()) sb.AppendLine().Append(await Probe(u).ConfigureAwait(false));
                return sb.ToString();
            }).ContinueWith(t =>
            {
                _diagnosing = false;
                string report = t.IsFaulted ? "Diagnostica non riuscita: " + t.Exception?.GetBaseException().Message : t.Result;
                Log.Write("Diagnostica di rete:\n" + report);
                try { Clipboard.SetText(report); } catch (Exception) { }
                MessageBox.Show(report + "\n(Il rapporto è stato copiato negli appunti.)", "Diagnostica di rete",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private static async Task<string> Probe(string url)
        {
            var sb = new StringBuilder();
            sb.AppendLine(url);
            try
            {
                var uri = new Uri(url);
                sb.AppendLine("  proxy: " + (Net.ProxyFor(uri) ?? "nessuno (diretta)"));
                var watch = Stopwatch.StartNew();
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20)))
                using (var r = await Net.GetHeadersAsync(uri, true, TimeSpan.FromSeconds(15), cts.Token).ConfigureAwait(false))
                {
                    sb.AppendLine($"  risposta: HTTP {(int)r.StatusCode} in {watch.ElapsedMilliseconds} ms, {Net.ContentType(r)}");
                    if (Net.Header(r, "icy-metaint") != null) sb.AppendLine("  titoli ICY: sì");
                    if (Net.Header(r, "Via") != null) sb.AppendLine("  Via: " + Net.Header(r, "Via"));
                    if ((int)r.StatusCode >= 400) return sb.ToString();
                    using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (cts.Token.Register(() => r.Dispose()))
                    {
                        var buf = new byte[16384];
                        long total = 0;
                        watch.Restart();
                        try
                        {
                            while (total < 128 * 1024 && watch.Elapsed < TimeSpan.FromSeconds(8))
                            {
                                int n = await s.ReadAsync(buf, 0, buf.Length, cts.Token).ConfigureAwait(false);
                                if (n <= 0) break;
                                total += n;
                            }
                        }
                        catch (Exception) when (total > 0) { }
                        double secs = Math.Max(0.001, watch.Elapsed.TotalSeconds);
                        sb.AppendLine($"  ricevuti {total / 1024} KB in {secs:0.0} s ({total * 8 / 1000 / secs:0} kbit/s)");
                    }
                }
            }
            catch (NetException e) { sb.AppendLine("  errore: " + e.Message); }
            catch (Exception e) { sb.AppendLine("  errore: " + e.Message); }
            return sb.ToString();
        }

        #endregion

        private bool _quitting;

        private void Quit()
        {
            _quitting = true;
            _settings.Save();
            _player.Stop();
            _icon.Visible = false;
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _watcher?.Dispose();
                _reloadTimer.Dispose();
                _onAir.Dispose();
                _clock.Dispose();
                _hotKeys?.Dispose();
                Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
                _imageCts?.Cancel();
                _player.Dispose();
                _icon.Dispose();
                _menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
