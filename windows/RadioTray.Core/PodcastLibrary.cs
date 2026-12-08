using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RadioTray
{
    /// <summary>Un podcast del sito dei podcast (sito/podcast/podcast.json) con le sue ultime puntate.</summary>
    public sealed class PodcastShow
    {
        public string Id = "", Title = "", Author = "", Image, Site;
        public bool Added;   // aggiunto dal sito con Scopri (puntate da Apple Podcasts o Spreaker)
        public List<Episode> Episodes = new List<Episode>();
    }

    /// <summary>
    /// I podcast seguiti, come li prepara ogni ora il sito dei podcast (podcast/episodi.json): le app non leggono i feed
    /// (certificati che macOS 10.13 non riconosce, proxy dell'ufficio), ma il file del sito. Gli id delle puntate sono
    /// quelli del sito, così posizioni, ascoltate e coda valgono ovunque.
    /// </summary>
    public static class PodcastLibrary
    {
        public const string EpisodesUrl = "https://paselsoft.github.io/radiotray-mac/podcast/episodi.json";
        public const string SiteUrl = "https://paselsoft.github.io/radiotray-mac/podcast/";

        /// <summary>I podcast con le puntate (dalla più recente); null se il file non si capisce.</summary>
        public static List<PodcastShow> Parse(string json)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("podcasts", out var p) && p is List<object> list)) return null;
            var shows = new List<PodcastShow>();
            foreach (var o in list.OfType<Dictionary<string, object>>())
            {
                var show = new PodcastShow { Id = Str(o, "id"), Title = Str(o, "title"), Author = Str(o, "author"), Image = Http(Str(o, "image")), Site = Http(Str(o, "site")) };
                if (show.Id.Length == 0 || show.Title.Length == 0) continue;
                if (o.TryGetValue("episodes", out var e) && e is List<object> eps)
                    foreach (var x in eps.OfType<Dictionary<string, object>>())
                    {
                        string url = Str(x, "url");
                        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || Str(x, "id").Length == 0) continue;
                        var ep = new Episode
                        {
                            Id = Str(x, "id"), Title = Str(x, "title"), Url = url, Image = Http(Str(x, "image")), Link = Http(Str(x, "link")),
                            Podcast = show.Title, PodcastImage = show.Image,
                            Duration = x.TryGetValue("duration", out var d) && d is double dd ? dd : 0,
                        };
                        if (DateTime.TryParse(Str(x, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date))
                            ep.Date = DateTime.SpecifyKind(date, DateTimeKind.Utc);
                        show.Episodes.Add(ep);
                    }
                show.Episodes = show.Episodes.OrderByDescending(x => x.Date ?? DateTime.MinValue).ToList();
                shows.Add(show);
            }
            return shows;
        }

        /// <summary>Le puntate più recenti di tutti i podcast (le ascoltate in fondo all'elenco non compaiono).</summary>
        public static List<Episode> Latest(IEnumerable<PodcastShow> shows, PodcastState state, int max) =>
            shows.SelectMany(s => s.Episodes).Where(e => !state.IsDone(e.Id))
                 .OrderByDescending(e => e.Date ?? DateTime.MinValue).Take(max).ToList();

        /// <summary>"● nuova": uscita da meno di 3 giorni, non ancora iniziata né ascoltata.</summary>
        public static bool IsNew(Episode e, PodcastState state, DateTime nowUtc) =>
            e.Date != null && nowUtc - e.Date.Value < TimeSpan.FromDays(3) && !state.IsDone(e.Id) && state.Position(e.Id) <= 0;

        /// <summary>La puntata con quell'id, oppure null.</summary>
        public static Episode Find(IEnumerable<PodcastShow> shows, string id) =>
            shows?.SelectMany(s => s.Episodes).FirstOrDefault(e => e.Id == id);

        /// <summary>Voce del menu: "● ven 4 dic · Titolo  (riprendi da 12:30)", "✓ …" se ascoltata.</summary>
        public static string Label(Episode e, PodcastState state, DateTime nowUtc, bool withPodcast)
        {
            string text = Podcasts.Label(e);
            if (withPodcast && !string.IsNullOrEmpty(e.Podcast)) text = e.Podcast + " · " + text;
            double pos = state.Position(e.Id);
            string mark = state.IsDone(e.Id) ? "✓ " : IsNew(e, state, nowUtc) ? "● " : "";
            return mark + text + (pos > 0 ? "  (riprendi da " + Podcasts.Clock(pos) + ")" : "");
        }

        /// <summary>
        /// I podcast aggiunti dal sito con Scopri (campo "added" dello stato condiviso), senza puntate: si leggono con
        /// <see cref="AddedEpisodesUrl"/> e <see cref="EpisodesFromApple"/> / <see cref="EpisodesFromSpreaker"/>.
        /// L'id del podcast è la "key" del sito ("a123", "s456").
        /// </summary>
        public static List<(PodcastShow show, string source, string remoteId)> AddedShows(PodcastState state)
        {
            var list = new List<(PodcastShow, string, string)>();
            if (!(state?.Added is List<object> added)) return list;
            foreach (var o in added.OfType<Dictionary<string, object>>())
            {
                string source = Str(o, "source"), key = Str(o, "key");
                string remoteId = o.TryGetValue("id", out var v) ? (v is double d ? ((long)d).ToString(CultureInfo.InvariantCulture) : (v as string ?? "")) : "";
                if ((source != "apple" && source != "spreaker") || key.Length == 0 || remoteId.Length == 0 || Str(o, "title").Length == 0) continue;
                list.Add((new PodcastShow { Id = key, Title = Str(o, "title"), Author = Str(o, "author"), Image = Http(Str(o, "image")), Added = true }, source, remoteId));
            }
            return list;
        }

        public static string AddedEpisodesUrl(string source, string remoteId) => source == "apple"
            ? "https://itunes.apple.com/lookup?id=" + Uri.EscapeDataString(remoteId) + "&entity=podcastEpisode&limit=30&country=it"
            : "https://api.spreaker.com/v2/shows/" + Uri.EscapeDataString(remoteId) + "/episodes?limit=30";

        /// <summary>Puntate dal lookup di Apple Podcasts (stessi id del sito: "a" + trackId); null se non si capisce.</summary>
        public static List<Episode> EpisodesFromApple(string json, PodcastShow show)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("results", out var r) && r is List<object> results)) return null;
            var list = new List<Episode>();
            foreach (var x in results.OfType<Dictionary<string, object>>())
            {
                if (Str(x, "wrapperType") != "podcastEpisode" || Http(Str(x, "episodeUrl")) == null || !(x.TryGetValue("trackId", out var t) && t is double track)) continue;
                list.Add(Added(show, "a" + ((long)track).ToString(CultureInfo.InvariantCulture), Str(x, "trackName"), Str(x, "episodeUrl"), Str(x, "releaseDate"),
                               x.TryGetValue("trackTimeMillis", out var ms) && ms is double msd ? Math.Round(msd / 1000) : 0, Str(x, "artworkUrl600"), Str(x, "trackViewUrl")));
            }
            return list.OrderByDescending(e => e.Date ?? DateTime.MinValue).ToList();
        }

        /// <summary>Puntate dal servizio di Spreaker (id "s" + episode_id, come il sito); null se non si capisce.</summary>
        public static List<Episode> EpisodesFromSpreaker(string json, PodcastShow show)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            var response = root != null && root.TryGetValue("response", out var r) ? r as Dictionary<string, object> : null;
            if (response == null || !(response.TryGetValue("items", out var i) && i is List<object> items)) return null;
            var list = new List<Episode>();
            foreach (var x in items.OfType<Dictionary<string, object>>())
            {
                if (Http(Str(x, "playback_url")) == null || !(x.TryGetValue("episode_id", out var e) && e is double id)) continue;
                string date = Str(x, "published_at");
                list.Add(Added(show, "s" + ((long)id).ToString(CultureInfo.InvariantCulture), Str(x, "title"), Str(x, "playback_url"),
                               date.Length > 0 ? date.Replace(" ", "T") + "Z" : "",
                               x.TryGetValue("duration", out var ms) && ms is double msd ? Math.Round(msd / 1000) : 0,
                               Str(x, "image_original_url").Length > 0 ? Str(x, "image_original_url") : Str(x, "image_url"), Str(x, "site_url")));
            }
            return list.OrderByDescending(e => e.Date ?? DateTime.MinValue).ToList();
        }

        private static Episode Added(PodcastShow show, string id, string title, string url, string date, double duration, string image, string link)
        {
            var ep = new Episode { Id = id, Title = title.Length > 0 ? title : "Puntata", Url = url, Duration = duration, Image = Http(image), Link = Http(link),
                                   Podcast = show.Title, PodcastImage = show.Image };
            if (DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d))
                ep.Date = DateTime.SpecifyKind(d, DateTimeKind.Utc);
            return ep;
        }

        private static string Str(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) ? (v as string ?? "").Trim() : "";
        private static string Http(string s) => s.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? s : null;
    }

    /// <summary>
    /// Stato dei podcast condiviso con il sito (file radiotray-podcast.json del Gist della sincronizzazione):
    /// posizioni {id: {s: secondi, t: quando in ms, d: durata}}, ascoltate {id: quando}, coda [id] con queueAt,
    /// e i podcast aggiunti dal sito ("added"/"addedAt"), che le app conservano senza toccarli.
    /// Unione come nel sito: vince la posizione più recente, le ascoltate si sommano, la coda modificata per ultima.
    /// </summary>
    public sealed class PodcastState
    {
        public sealed class Pos { public double S; public long T; public double D; }

        public readonly Dictionary<string, Pos> Positions = new Dictionary<string, Pos>();
        public readonly Dictionary<string, long> Done = new Dictionary<string, long>();
        public List<string> Queue = new List<string>();
        public long QueueAt;
        public object Added = new List<object>();
        public long AddedAt;

        public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static PodcastState Parse(string json)
        {
            var st = new PodcastState();
            Dictionary<string, object> root = null;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { }
            if (root == null) return st;
            if (root.TryGetValue("pos", out var p) && p is Dictionary<string, object> pos)
                foreach (var kv in pos)
                    if (kv.Value is Dictionary<string, object> o && o.TryGetValue("s", out var s) && s is double sec)
                        st.Positions[kv.Key] = new Pos { S = sec, T = Long(o, "t"), D = o.TryGetValue("d", out var d) && d is double dd ? dd : 0 };
            if (root.TryGetValue("done", out var dn) && dn is Dictionary<string, object> done)
                foreach (var kv in done) if (kv.Value is double t) st.Done[kv.Key] = (long)t;
            if (root.TryGetValue("queue", out var q) && q is List<object> queue) st.Queue = queue.OfType<string>().Distinct().ToList();
            st.QueueAt = Long(root, "queueAt");
            if (root.TryGetValue("added", out var a) && a != null) st.Added = a;
            st.AddedAt = Long(root, "addedAt");
            return st;
        }

        private static long Long(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) && v is double d ? (long)d : 0;

        public string ToJson()
        {
            var pos = new Dictionary<string, object>();
            foreach (var kv in Positions.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var o = new Dictionary<string, object> { ["s"] = Math.Floor(kv.Value.S), ["t"] = kv.Value.T };
                if (kv.Value.D > 0) o["d"] = Math.Floor(kv.Value.D);
                pos[kv.Key] = o;
            }
            var done = new Dictionary<string, object>();
            foreach (var kv in Done.OrderBy(k => k.Key, StringComparer.Ordinal)) done[kv.Key] = kv.Value;
            return Json.Write(new Dictionary<string, object>
            {
                ["pos"] = pos, ["done"] = done, ["queue"] = Queue.Cast<object>().ToList(), ["queueAt"] = QueueAt,
                ["added"] = Added, ["addedAt"] = AddedAt,
            });
        }

        public bool Same(PodcastState other) => other != null && ToJson() == other.ToJson();

        public double Position(string id) => id != null && Positions.TryGetValue(id, out var p) ? p.S : 0;
        public bool IsDone(string id) => id != null && Done.ContainsKey(id);
        public bool InQueue(string id) => id != null && Queue.Contains(id);

        /// <summary>Come il sito: negli ultimi 30 secondi la puntata è ascoltata, dopo i primi 5 si ricorda il punto.</summary>
        public void SetPosition(string id, double seconds, double duration, long now)
        {
            if (id == null) return;
            if (duration > 0 && seconds > duration - 30) { MarkDone(id, now); return; }
            if (seconds <= 5) return;
            Positions[id] = new Pos { S = Math.Floor(seconds), T = now, D = duration > 0 ? Math.Floor(duration) : 0 };
            Done.Remove(id);
        }

        /// <summary>Ascoltata: niente più posizione, fuori dalla coda.</summary>
        public void MarkDone(string id, long now)
        {
            Positions.Remove(id);
            Done[id] = now;
            if (Queue.Remove(id)) QueueAt = now;
        }

        public void MarkNotDone(string id, long now)
        {
            Done.Remove(id);
        }

        public void ToggleQueue(string id, long now)
        {
            if (!Queue.Remove(id)) Queue.Add(id);
            QueueAt = now;
        }

        /// <summary>La puntata dopo questa nella coda (o la prima, se questa non c'è), oppure null.</summary>
        public string NextInQueue(string afterId)
        {
            int i = Queue.IndexOf(afterId);
            var rest = i >= 0 ? Queue.Skip(i + 1) : Queue;
            return rest.FirstOrDefault(id => id != afterId);
        }

        /// <summary>Unione di due stati (questo computer e il Gist), uguale a quella del sito.</summary>
        public static PodcastState Merge(PodcastState local, PodcastState remote)
        {
            var o = new PodcastState();
            foreach (var kv in local.Positions) o.Positions[kv.Key] = kv.Value;
            foreach (var kv in remote.Positions)
                if (!o.Positions.TryGetValue(kv.Key, out var p) || kv.Value.T > p.T) o.Positions[kv.Key] = kv.Value;
            foreach (var kv in local.Done) o.Done[kv.Key] = kv.Value;
            foreach (var kv in remote.Done)
                if (!o.Done.TryGetValue(kv.Key, out var t) || kv.Value > t) o.Done[kv.Key] = kv.Value;
            // ripresa dopo essere stata segnata come ascoltata → di nuovo da ascoltare; altrimenti vince "ascoltata"
            foreach (var id in o.Done.Keys.ToList())
            {
                if (!o.Positions.TryGetValue(id, out var p)) continue;
                if (p.T > o.Done[id]) o.Done.Remove(id); else o.Positions.Remove(id);
            }
            bool remoteQueue = remote.QueueAt > local.QueueAt;
            o.Queue = (remoteQueue ? remote.Queue : local.Queue).ToList();
            o.QueueAt = remoteQueue ? remote.QueueAt : local.QueueAt;
            bool remoteAdded = remote.AddedAt > local.AddedAt;
            o.Added = remoteAdded ? remote.Added : local.Added;
            o.AddedAt = remoteAdded ? remote.AddedAt : local.AddedAt;
            return o;
        }
    }
}
