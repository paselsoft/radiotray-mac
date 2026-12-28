using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace RadioTray
{
    /// <summary>Podcast, puntate da riascoltare e serie TV. Stato, coda e posizioni sono gli stessi del sito e delle altre app.</summary>
    internal sealed partial class TrayApp
    {
        private const int EpisodeStep = 30;   // secondi avanti e indietro
        private static readonly System.Globalization.CultureInfo Italian = System.Globalization.CultureInfo.GetCultureInfo("it-IT");
        private static string PositionsPath => Path.Combine(AppPaths.Folder, "posizioni-puntate.json");
        private static string KnownPath => Path.Combine(AppPaths.Folder, "serie-episodi-noti.json");

        private Episode _episode;          // in ascolto (o in pausa) una puntata, non una radio
        private double _episodeStart;      // da dove riparte, in secondi
        private DateTime _positionSaved;
        private readonly EpisodePositions _positions = EpisodePositions.Parse(ReadText(PositionsPath));   // puntate dei programmi, che non sono sul sito
        private string _raiPath;           // pagina di RaiPlay Sound del programma in onda
        private EpisodesWindow _episodesWindow;

        private PodcastState _podcasts = PodcastState.Parse(ReadText(AppPaths.Podcasts));
        private List<PodcastShow> _podcastShows;
        private DateTime _podcastsAt;
        private long _podcastsAddedAt;     // i podcast aggiunti dal sito com'erano all'ultimo caricamento
        private bool _podcastsLoading;

        private SeriesState _series = SeriesState.Parse(ReadText(AppPaths.Series));
        private Dictionary<string, SeriesTitle> _seriesTitles;
        private DateTime _seriesCatalogAt;
        private readonly Dictionary<string, List<SeriesEpisode>> _seriesEpisodes = new Dictionary<string, List<SeriesEpisode>>();
        private bool _seriesLoading;
        private Dictionary<string, object> _known;   // {"known": {episodio: quando è comparso (0 = c'era già)}, "checked": [serie], "notified": [episodi]}
        private DateTime _nextLibrary = DateTime.Now.AddSeconds(10);

        private static string ReadText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write(path + " non leggibile: " + e.Message); return null; }
        }

        private static void Save(string path, string text)
        {
            try { Ui.WriteText(path, text); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Impossibile salvare " + path + ": " + e.Message); }
        }

        /// <summary>Quello che si è toccato qui arriva presto sul sito e sugli altri computer.</summary>
        private void SyncSoon() { if (SyncEnabled && _nextSync > DateTime.Now.AddSeconds(10)) _nextSync = DateTime.Now.AddSeconds(10); }

        private void CheckLibrary()
        {
            if (DateTime.Now < _nextLibrary) return;
            _nextLibrary = DateTime.Now.AddMinutes(30);
            LoadPodcasts(false);
            LoadSeries();
        }

        #region La puntata in ascolto

        private double EpisodePosition => _player.State != PlayerState.Stopped ? _player.Position : _episodeStart;
        private double EpisodeDuration => _player.Duration > 0 ? _player.Duration : _episode?.Duration ?? 0;
        private string EpisodeClock => Podcasts.Clock(EpisodePosition) + (EpisodeDuration > 0 ? " / " + Podcasts.Clock(EpisodeDuration) : "");

        /// <summary>Ascolta una puntata da dove si era arrivati, anche sul sito o su un altro computer.</summary>
        private void PlayEpisode(Episode ep, string name, string image)
        {
            LeaveEpisode();
            string day = ep.Date?.ToLocalTime().ToString("d MMM", Italian).Replace(".", "");
            _opened = true;
            _group = null;
            _station = new Station
            {
                Name = name + (day == null ? "" : " · " + day), Url = ep.Url, Image = ep.Image ?? image, Notifications = false,
                Direct = !ep.Url.Contains("relinker"),   // le puntate Rai passano dal relinker, come le dirette
            };
            _episode = ep;
            _episodeStart = ep.Id != null ? _podcasts.Position(ep.Id) : _positions.Get(ep.Url);
            if (ep.Id != null && _podcasts.IsDone(ep.Id)) { _podcasts.MarkNotDone(ep.Id, PodcastState.Now()); _episodeStart = 0; }
            Log.Write($"Puntata: «{name}», «{ep.Title}»" + (_episodeStart > 0 ? " da " + Podcasts.Clock(_episodeStart) : ""));
            Play();
        }

        private void PlayPodcast(Episode ep) => PlayEpisode(ep, ep.Podcast, ep.PodcastImage);

        /// <summary>Si passa ad altro: si ricorda il punto.</summary>
        private void LeaveEpisode()
        {
            if (_episode == null) return;
            SavePosition(true);
            _episode = null;
            _episodeStart = 0;
        }

        /// <summary>Chiude la puntata: torna pronta l'ultima radio dell'elenco.</summary>
        private void CloseEpisode()
        {
            LeaveEpisode();
            _opened = false;
            RestoreStation();
            _player.Stop();
            Refresh();
        }

        private void SavePosition(bool force)
        {
            if (_episode == null || (!force && (DateTime.UtcNow - _positionSaved).TotalSeconds < 10)) return;
            double at = EpisodePosition, length = EpisodeDuration;
            if (!force && length > 0 && at > length - 30) return;   // tra poco finisce: ci pensa EpisodeFinished, che sa anche la prossima della coda
            _positionSaved = DateTime.UtcNow;
            if (_episode.Id != null)
            {
                _podcasts.SetPosition(_episode.Id, at, length, PodcastState.Now());
                Save(AppPaths.Podcasts, _podcasts.ToJson());
                if (force) SyncSoon();
                return;
            }
            _positions.Set(_episode.Url, at, length);
            Save(PositionsPath, _positions.ToJson());
        }

        private void SeekEpisode(double seconds)
        {
            if (_episode == null) return;
            double to = Math.Max(0, EpisodeDuration > 0 ? Math.Min(EpisodeDuration - 5, seconds) : seconds);
            Log.Write("Puntata: vado a " + Podcasts.Clock(to));
            if (_player.State == PlayerState.Playing) _player.SeekTo(to);
            else
            {
                bool connecting = _player.State == PlayerState.Connecting;
                _episodeStart = to;
                if (connecting) StartEpisode();
            }
            SavePosition(true);
            UpdateNowPlaying();
        }

        private void StartEpisode() => _player.Play(_station.Url, _station.Direct, _station.Mirrors, true, _episodeStart);

        /// <summary>Finita, o segnata come ascoltata: parte la prossima della coda, se c'è.</summary>
        private void EpisodeFinished()
        {
            if (_episode == null) return;
            var ended = _episode;
            string name = _station.Name;
            bool playing = _player.State != PlayerState.Stopped;   // segnata mentre è in pausa: non parte niente
            Episode next = null;
            if (ended.Id != null)
            {
                string nextId = playing ? _podcasts.NextInQueue(ended.Id) : null;
                _podcasts.MarkDone(ended.Id, PodcastState.Now());
                Save(AppPaths.Podcasts, _podcasts.ToJson());
                SyncSoon();
                next = nextId == null ? null : PodcastLibrary.Find(_podcastShows, nextId);
            }
            else
            {
                _positions.Set(ended.Url, 0, 0);
                Save(PositionsPath, _positions.ToJson());
            }
            _episode = null;   // la posizione non serve più
            _episodeStart = 0;
            Log.Write("Puntata finita");
            _desktop.Notify(next == null ? "Puntata finita" : "Prossima puntata della coda", next == null ? name : next.Podcast + " · " + next.Title);
            if (next != null) PlayPodcast(next); else CloseEpisode();
        }

        private void ToggleQueue(string id)
        {
            _podcasts.ToggleQueue(id, PodcastState.Now());
            Save(AppPaths.Podcasts, _podcasts.ToJson());
            SyncSoon();
            Refresh();
        }

        private IEnumerable<Entry> EpisodeEntries()
        {
            string name = Short(_episode.Title), id = _episode.Id, link = _episode.Link;
            // mentre suona il tempo non c'è: rifare il menu ogni secondo lo chiuderebbe
            yield return _player.State == PlayerState.Stopped ? Item($"▶ Riprendi «{name}» da {Podcasts.Clock(_episodeStart)}", Play) : Item($"⏸ Pausa «{name}»", Stop);
            yield return Item($"Indietro di {EpisodeStep} secondi", () => SeekEpisode(EpisodePosition - EpisodeStep));
            yield return Item($"Avanti di {EpisodeStep} secondi", () => SeekEpisode(EpisodePosition + EpisodeStep));
            if (id != null)
            {
                yield return Item(_podcasts.InQueue(id) ? "✓ In coda (clic: togli)" : "+ Aggiungi alla coda", () => ToggleQueue(id));
                yield return Item("✓ Segna come ascoltata", EpisodeFinished);
            }
            if (link != null) yield return Item("Pagina della puntata", () => Open(link));
            yield return Item("Chiudi la puntata", CloseEpisode);
        }

        #endregion

        #region Podcast

        /// <summary>Scarica l'elenco delle puntate dal sito (al massimo una volta ogni ora) e quelle dei podcast aggiunti con Scopri.</summary>
        private async void LoadPodcasts(bool force)
        {
            if (_podcastsLoading || (!force && _podcastShows != null && DateTime.UtcNow - _podcastsAt < TimeSpan.FromMinutes(59))) return;
            _podcastsLoading = true;
            var added = PodcastLibrary.AddedShows(_podcasts);
            long addedAt = _podcasts.AddedAt;
            try
            {
                var shows = await Task.Run(async () =>
                {
                    var list = PodcastLibrary.Parse(await ImageCache.GetString(PodcastLibrary.EpisodesUrl, CancellationToken.None).ConfigureAwait(false)) ?? throw new NetException("il sito non risponde come previsto");
                    foreach (var (show, source, remoteId) in added)
                    {
                        try
                        {
                            string json = await ImageCache.GetString(PodcastLibrary.AddedEpisodesUrl(source, remoteId), CancellationToken.None).ConfigureAwait(false);
                            show.Episodes = (source == "apple" ? PodcastLibrary.EpisodesFromApple(json, show) : PodcastLibrary.EpisodesFromSpreaker(json, show)) ?? new List<Episode>();
                        }
                        catch (Exception e) { Log.Write($"Puntate di «{show.Title}» non scaricate: {e.Message}"); }
                        list.Add(show);
                    }
                    return list;
                });
                _podcastShows = shows;
                _podcastsAt = DateTime.UtcNow;
                _podcastsAddedAt = addedAt;
            }
            catch (Exception e)
            {
                Log.Write("Elenco dei podcast non scaricato: " + e.GetBaseException().Message);
                if (_podcastShows == null) _nextLibrary = DateTime.Now.AddMinutes(3);
            }
            _podcastsLoading = false;
            Refresh();
        }

        private Entry PodcastsMenu()
        {
            var m = new List<Entry>();
            var site = Item("Apri il sito dei podcast", () => Open(PodcastLibrary.SiteUrl));
            if (_podcastShows == null)
            {
                m.Add(Item(_podcastsLoading ? "Caricamento…" : "Elenco non ancora scaricato (clic: riprova)", _podcastsLoading ? null : () => LoadPodcasts(true)));
                m.Add(site);
                return Sub("🎧 Podcast", m);
            }
            var now = DateTime.UtcNow;
            Entry One(Episode ep, bool withPodcast)
            {
                bool current = _episode != null && _episode.Id == ep.Id;
                // di quella in ascolto non si scrive il punto, che cambia di continuo
                string text = current ? "▶ " + (withPodcast ? ep.Podcast + " · " : "") + Podcasts.Label(ep) : PodcastLibrary.Label(ep, _podcasts, now, withPodcast);
                return Item(TrackInfo.Truncate(text, 90), () => { if (current && _episode != null) { if (_player.State == PlayerState.Stopped) Play(); } else PlayPodcast(ep); });
            }
            var queue = _podcasts.Queue.Select(id => PodcastLibrary.Find(_podcastShows, id)).Where(x => x != null).ToList();
            if (queue.Count > 0)
            {
                m.Add(Item($"Da ascoltare ({queue.Count})", null));
                m.AddRange(queue.Select(e => One(e, true)));
                m.Add(Line);
            }
            m.Add(Item("Nuove puntate", null));
            m.AddRange(PodcastLibrary.Latest(_podcastShows, _podcasts, 12).Where(e => !_podcasts.InQueue(e.Id)).Select(e => One(e, true)));
            m.Add(Line);
            bool addedTitle = false;
            foreach (var show in _podcastShows.Where(x => x.Episodes.Count > 0))
            {
                if (show.Added && !addedTitle) { addedTitle = true; m.Add(Line); m.Add(Item("Aggiunti dal sito (Scopri)", null)); }
                int fresh = show.Episodes.Count(e => PodcastLibrary.IsNew(e, _podcasts, now));
                var list = show.Episodes.Take(15).Select(e => One(e, false)).ToList();
                if (show.Site != null) { list.Add(Line); list.Add(Item("Sito del podcast", () => Open(show.Site))); }
                m.Add(Sub(Short(show.Title) + (fresh > 0 ? $"  ● {fresh}" : ""), list));
            }
            m.Add(Line);
            m.Add(site);
            return Sub("🎧 Podcast", m);
        }

        #endregion

        #region Riascolta: le ultime puntate dei programmi della radio

        /// <summary>"Riascolta le ultime puntate…" di un programma, oppure null se non ha un podcast.</summary>
        private Entry ReplayEntry(Show show)
        {
            string path = show.FromService ? _raiPath : null;
            if (path == null && Artwork.PodcastName(show) == null) return null;
            return Item("⟲ Riascolta le ultime puntate…", () =>
            {
                _episodesWindow?.Close();
                var w = _episodesWindow = new EpisodesWindow(_on, show.Name, () => path != null ? RaiEpisodes(path) : ShowEpisodes(show),
                    e => { double at = _positions.Get(e.Url); return Podcasts.Label(e) + (at > 0 ? "  (riprendi da " + Podcasts.Clock(at) + ")" : ""); },
                    e => PlayEpisode(e, show.Name, show.Cover));
                w.Closed += (s, a) => { if (_episodesWindow == w) _episodesWindow = null; };
                w.Show();
                w.Activate();
            });
        }

        internal static async Task<List<Episode>> RaiEpisodes(string path)
        {
            string json = await ImageCache.GetString("https://www.raiplaysound.it" + path, CancellationToken.None).ConfigureAwait(false);
            return Podcasts.EpisodesFromRaiProgramJson(json ?? throw new NetException("RaiPlay Sound non risponde")) ?? throw new NetException("Elenco delle puntate non leggibile");
        }

        /// <summary>Dal feed del podcast, trovato nel catalogo di Apple; se non si legge, dall'elenco preparato dal sito.</summary>
        internal static async Task<List<Episode>> ShowEpisodes(Show show)
        {
            string name = Artwork.PodcastName(show);
            try
            {
                string json = await ImageCache.GetString(Artwork.PodcastSearchUrl(name), CancellationToken.None).ConfigureAwait(false);
                string feed = json == null ? null : Podcasts.FeedUrlFromJson(json, name, show.Publisher);
                string xml = feed == null ? null : await ImageCache.GetString(feed, CancellationToken.None).ConfigureAwait(false);
                var list = xml == null ? null : Podcasts.EpisodesFromRss(xml);
                if (list != null && list.Count > 0) return list;
            }
            catch (Exception e) { Log.Write($"Feed di «{name}» non letto: {e.Message}"); }
            string site = await ImageCache.GetString(Podcasts.SiteEpisodesUrl, CancellationToken.None).ConfigureAwait(false);
            return (site == null ? null : Podcasts.EpisodesFromSiteJson(site, show.Station, show.Name)) ?? throw new NetException("Podcast non trovato");
        }

        #endregion

        #region Serie TV

        private Dictionary<string, object> Known()
        {
            if (_known != null) return _known;
            try { _known = Json.Parse(ReadText(KnownPath) ?? "{}") as Dictionary<string, object>; } catch (Json.JsonException) { }
            _known ??= new Dictionary<string, object>();
            if (!(_known.TryGetValue("known", out var k) && k is Dictionary<string, object>)) _known["known"] = new Dictionary<string, object>();
            foreach (string list in new[] { "checked", "notified" }) if (!(_known.TryGetValue(list, out var v) && v is List<object>)) _known[list] = new List<object>();
            return _known;
        }

        /// <summary>Uscito da meno di 30 giorni, dopo il primo controllo della serie su questo computer, e non ancora visto.</summary>
        private bool IsNew(SeriesEpisode e) =>
            !_series.IsSeen(e.Id) && ((Dictionary<string, object>)Known()["known"]).TryGetValue(e.Id, out var t) && t is double ms && ms > 0 && PodcastState.Now() - ms < 30L * 86400000;

        /// <summary>Catalogo dal sito (al massimo ogni 6 ore) ed episodi delle serie seguite da RaiPlay; avvisa di quelli nuovi.</summary>
        private async void LoadSeries()
        {
            var followed = _series.Followed.ToList();
            if (_seriesLoading || followed.Count == 0) return;
            _seriesLoading = true;
            try
            {
                bool needCatalog = _seriesTitles == null || DateTime.UtcNow - _seriesCatalogAt > TimeSpan.FromHours(6);
                var before = _seriesTitles;
                var (titles, episodes) = await Task.Run(async () =>
                {
                    var t = needCatalog ? SeriesLibrary.ParseCatalog(await ImageCache.GetString(SeriesLibrary.CatalogUrl, CancellationToken.None).ConfigureAwait(false)) ?? before : before;
                    var found = new Dictionary<string, List<SeriesEpisode>>();
                    foreach (string id in followed)
                    {
                        if (t == null || !t.TryGetValue(id, out var title)) continue;
                        var list = new List<SeriesEpisode>();
                        foreach (string path in title.SetPaths)
                        {
                            try { list.AddRange(SeriesLibrary.ParseSet(await ImageCache.GetString(SeriesLibrary.RaiPlay + path, CancellationToken.None).ConfigureAwait(false), id) ?? new List<SeriesEpisode>()); }
                            catch (Exception e) { Log.Write($"RaiPlay non risponde per «{title.Title}»: {e.Message}"); }
                        }
                        if (list.Count > 0) found[id] = list;
                    }
                    return (t, found);
                });
                if (titles == null) throw new NetException("il sito non risponde come previsto");
                if (needCatalog) { _seriesTitles = titles; _seriesCatalogAt = DateTime.UtcNow; }
                var fresh = NoteEpisodes(episodes);
                if (fresh.Count > 0)
                {
                    var first = fresh[0];
                    string name = _seriesTitles.TryGetValue(first.TitleId, out var st) ? st.Title : "Serie TV";
                    bool one = fresh.Count == 1;
                    _desktop.Notify(one ? "Nuovo episodio: " + name : $"{fresh.Count} episodi nuovi delle serie che segui", one ? first.Label : string.Join(", ", fresh.Take(3).Select(e => e.Label)),
                                    false, one ? "▶ Guarda su RaiPlay" : "Apri il sito", () => Open(one ? first.Url : SeriesLibrary.SiteUrl));
                }
            }
            catch (Exception e) { Log.Write("Serie TV non aggiornate: " + e.GetBaseException().Message); }
            _seriesLoading = false;
            Refresh();
        }

        /// <summary>Segna gli episodi visti per la prima volta e restituisce quelli da annunciare.</summary>
        private List<SeriesEpisode> NoteEpisodes(Dictionary<string, List<SeriesEpisode>> episodes)
        {
            var data = Known();
            var known = (Dictionary<string, object>)data["known"];
            List<object> done = (List<object>)data["checked"], notified = (List<object>)data["notified"];
            double now = PodcastState.Now();
            var fresh = new List<SeriesEpisode>();
            foreach (var (id, list) in episodes)
            {
                _seriesEpisodes[id] = list;
                bool first = !done.Contains(id);
                foreach (var e in list) if (!known.ContainsKey(e.Id)) known[e.Id] = first ? 0.0 : now;
                if (first) done.Add(id);
                fresh.AddRange(list.Where(IsNew).Where(e => !notified.Contains(e.Id)));
            }
            notified.AddRange(fresh.Select(e => (object)e.Id));
            if (notified.Count > 500) notified.RemoveRange(0, notified.Count - 500);
            Save(KnownPath, Json.Write(data));
            return fresh;
        }

        private Entry SeriesMenu()
        {
            var m = new List<Entry>();
            var ids = _series.Followed.ToList();
            var followed = _seriesTitles == null ? new List<string>() : ids.Where(_seriesTitles.ContainsKey).ToList();
            if (ids.Count == 0) m.Add(Item("Non segui ancora niente: premi «+ Segui» sul sito" + (SyncEnabled ? "" : " e attiva la sincronizzazione"), null));
            else if (_seriesTitles == null) m.Add(Item(_seriesLoading ? "Caricamento…" : "Catalogo non ancora scaricato (clic: riprova)", _seriesLoading ? null : LoadSeries));
            var fresh = followed.Where(_seriesEpisodes.ContainsKey).SelectMany(id => _seriesEpisodes[id]).Where(IsNew).ToList();
            if (fresh.Count > 0)
            {
                m.Add(Item($"Nuovi episodi ({fresh.Count})", null));
                m.AddRange(fresh.Take(15).Select(e => SeriesItem(e, true)));
                m.Add(Line);
            }
            foreach (string id in followed)
            {
                var t = _seriesTitles[id];
                var eps = _seriesEpisodes.TryGetValue(id, out var l) ? l : new List<SeriesEpisode>();
                var next = SeriesLibrary.Next(t, eps, _series);
                var sub = new List<Entry>();
                if (eps.Count == 0) sub.Add(Item(_seriesLoading ? "Caricamento…" : "Episodi non letti da RaiPlay", null));
                else if (next == null) sub.Add(Item("✓ Hai visto tutto quello che c'è su RaiPlay", null));
                else
                {
                    sub.Add(Item(t.Kind == "serie" ? "Prossimo episodio" : "Ultima puntata da vedere", null));
                    sub.Add(SeriesItem(next, false));
                    // gli altri della stessa stagione (serie) o le ultime puntate (programmi)
                    var around = t.Kind == "serie" ? eps.Where(e => e.Season == next.Season).ToList() : eps.Take(15).ToList();
                    if (around.Count > 1) { sub.Add(Line); sub.AddRange(around.Take(30).Select(e => SeriesItem(e, false))); }
                }
                sub.Add(Line);
                sub.Add(Item("Scheda sul sito delle serie TV", () => Open(SeriesLibrary.SiteUrl + "#t=" + Uri.EscapeDataString(id))));
                m.Add(Sub(Short(t.Title) + (eps.Count > 0 ? $"   (visti {eps.Count(e => _series.IsSeen(e.Id))} di {eps.Count})" : ""), sub));
            }
            m.Add(Line);
            m.Add(Item("Apri il sito delle serie TV", () => Open(SeriesLibrary.SiteUrl)));
            return Sub("📺 Serie TV", m);
        }

        private Entry SeriesItem(SeriesEpisode e, bool withTitle)
        {
            bool seen = _series.IsSeen(e.Id);
            string text = (seen ? "✓ " : IsNew(e) ? "● " : "") + (withTitle && _seriesTitles.TryGetValue(e.TitleId, out var t) ? t.Title + " · " : "") + e.Label;
            return Sub(TrackInfo.Truncate(text, 80) + (e.Duration.Length > 0 ? "  (" + e.Duration + ")" : ""), new[]
            {
                Item("▶ Guarda su RaiPlay", () => Open(e.Url)),
                Item(seen ? "↺ Segna da vedere" : "✓ Segna come visto", () =>
                {
                    _series.SetSeen(e.Id, !seen, PodcastState.Now());
                    Save(AppPaths.Series, _series.ToJson());
                    SyncSoon();
                    Refresh();
                }),
            });
        }

        #endregion

        /// <summary>Quello che arriva dalla sincronizzazione, unito a quello cambiato qui nel frattempo.</summary>
        private void TakeSynced(string podcastJson, string seriesJson)
        {
            if (podcastJson != null)
            {
                string id = _episode?.Id;
                double before = _podcasts.Position(id);
                _podcasts = PodcastState.Merge(_podcasts, PodcastState.Parse(podcastJson));
                Save(AppPaths.Podcasts, _podcasts.ToJson());
                // qui in pausa e intanto andata avanti altrove: si riprende da lì
                if (id != null && _player.State == PlayerState.Stopped && _podcasts.Position(id) is double at && at > 0 && at != before) _episodeStart = at;
                if (_podcastShows != null && _podcasts.AddedAt != _podcastsAddedAt) LoadPodcasts(true);   // aggiunto o tolto un podcast dal sito
            }
            if (seriesJson != null)
            {
                _series = SeriesState.Merge(_series, SeriesState.Parse(seriesJson));
                Save(AppPaths.Series, _series.ToJson());
                if (_series.Followed.Any(id => !_seriesEpisodes.ContainsKey(id) && (_seriesTitles == null || _seriesTitles.ContainsKey(id)))) LoadSeries();
            }
        }
    }
}
