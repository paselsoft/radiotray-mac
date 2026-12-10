using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace RadioTray
{
    /// <summary>Una serie o un programma del catalogo del sito delle serie TV (serie/catalogo.json).</summary>
    public sealed class SeriesTitle
    {
        public string Id = "", Kind = "serie", Title = "", Image;
        /// <summary>Le stagioni (o sezioni) da seguire: per le serie tutte quelle del blocco degli episodi, per i programmi la più recente.</summary>
        public List<string> SetPaths = new List<string>();
    }

    /// <summary>Un episodio di RaiPlay (da una stagione: …/ContentSet-….json).</summary>
    public sealed class SeriesEpisode
    {
        public string Id = "", TitleId = "", Season = "", Number = "", EpisodeTitle = "", Name = "", Duration = "", Url = "", Image;
        public string Label => Season.Length > 0 && Number.Length > 0 && EpisodeTitle.Length > 0
            ? $"S{Season} E{Number} · {EpisodeTitle}" : (Name.Length > 0 ? Name : "Episodio");
    }

    /// <summary>
    /// Serie TV di RaiPlay (come sito/serie/serie.js): il catalogo del sito, gli episodi letti da RaiPlay, il prossimo
    /// episodio da vedere. Il video si guarda su RaiPlay: l'app apre la pagina dell'episodio nel browser.
    /// </summary>
    public static class SeriesLibrary
    {
        public const string CatalogUrl = "https://paselsoft.github.io/radiotray-mac/serie/catalogo.json";
        public const string SiteUrl = "https://paselsoft.github.io/radiotray-mac/serie/";
        public const string RaiPlay = "https://www.raiplay.it";

        /// <summary>I titoli del catalogo per id; null se il file non si capisce.</summary>
        public static Dictionary<string, SeriesTitle> ParseCatalog(string json)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("titles", out var t) && t is Dictionary<string, object> titles)) return null;
            var output = new Dictionary<string, SeriesTitle>();
            foreach (var kv in titles)
            {
                if (!(kv.Value is Dictionary<string, object> o)) continue;
                var title = new SeriesTitle { Id = kv.Key, Kind = Str(o, "kind") == "programmi" ? "programmi" : "serie", Title = Str(o, "title"), Image = Str(o, "image") };
                if (title.Title.Length == 0) continue;
                if (title.Image.Length == 0) title.Image = null;
                var blocks = o.TryGetValue("blocks", out var b) && b is List<object> bl ? bl.OfType<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
                int bi = Math.Max(0, blocks.FindIndex(x => Regex.IsMatch(Str(x, "name"), "episodi|puntate", RegexOptions.IgnoreCase)));
                if (bi < blocks.Count && blocks[bi].TryGetValue("sets", out var s) && s is List<object> sets)
                {
                    var paths = sets.OfType<Dictionary<string, object>>().Select(x => Str(x, "path")).Where(p => p.StartsWith("/programmi/")).ToList();
                    title.SetPaths = title.Kind == "serie" ? paths : paths.Take(1).ToList();
                }
                output[kv.Key] = title;
            }
            return output;
        }

        /// <summary>Gli episodi di una stagione (…/ContentSet-….json di RaiPlay); null se non si capisce.</summary>
        public static List<SeriesEpisode> ParseSet(string json, string titleId)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("items", out var i) && i is List<object> items)) return null;
            var output = new List<SeriesEpisode>();
            foreach (var e in items.OfType<Dictionary<string, object>>())
            {
                string id = Regex.Replace(Str(e, "id"), "^ContentItem-", "");
                string link = Str(e, "weblink").Length > 0 ? Str(e, "weblink") : Str(e, "path_id");
                if (id.Length == 0 || !link.StartsWith("/")) continue;
                link = Regex.Replace(link, @"\.json$", ".html");
                if (!link.EndsWith(".html")) link += ".html";
                string image = e.TryGetValue("images", out var im) && im is Dictionary<string, object> images ? (Str(images, "landscape").Length > 0 ? Str(images, "landscape") : Str(images, "landscape43")) : "";
                output.Add(new SeriesEpisode
                {
                    Id = id, TitleId = titleId, Season = Str(e, "season"), Number = Str(e, "episode"), EpisodeTitle = Str(e, "episode_title"),
                    Name = Str(e, "name").Length > 0 ? Str(e, "name") : Str(e, "toptitle"), Duration = Str(e, "duration_in_minutes"),
                    Url = RaiPlay + link, Image = image.StartsWith("/dl/") ? RaiPlay + "/resizegd/400x-" + image : null,
                });
            }
            return output;
        }

        /// <summary>
        /// Il prossimo episodio: per le serie quello dopo l'ultimo visto (o il primo non visto), per i programmi la puntata
        /// più recente non vista (le stagioni dei programmi vanno dalla più recente). Null se sono tutti visti.
        /// </summary>
        public static SeriesEpisode Next(SeriesTitle title, IList<SeriesEpisode> episodes, SeriesState state)
        {
            if (title.Kind != "serie") return episodes.FirstOrDefault(e => !state.IsSeen(e.Id));
            int last = -1;
            for (int k = 0; k < episodes.Count; k++) if (state.IsSeen(episodes[k].Id)) last = k;
            return episodes.Skip(last + 1).FirstOrDefault(e => !state.IsSeen(e.Id)) ?? episodes.FirstOrDefault(e => !state.IsSeen(e.Id));
        }

        private static string Str(Dictionary<string, object> o, string k) =>
            o.TryGetValue(k, out var v) ? (v is string s ? s.Trim() : v is double d ? d.ToString(CultureInfo.InvariantCulture) : "") : "";
    }

    /// <summary>
    /// Serie seguite ed episodi visti, condivisi con il sito delle serie TV (file radiotray-serie.json del Gist):
    /// {follow: {id: {on, t}}, seen: {id: {on, t}}}; per ogni voce vince la modifica più recente.
    /// </summary>
    public sealed class SeriesState
    {
        public sealed class Flag { public bool On; public long T; }
        public readonly Dictionary<string, Flag> Follow = new Dictionary<string, Flag>();
        public readonly Dictionary<string, Flag> Seen = new Dictionary<string, Flag>();

        public static SeriesState Parse(string json)
        {
            var st = new SeriesState();
            Dictionary<string, object> root = null;
            try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
            catch (Json.JsonException) { }
            if (root == null) return st;
            Read(root, "follow", st.Follow);
            Read(root, "seen", st.Seen);
            return st;
        }

        private static void Read(Dictionary<string, object> root, string key, Dictionary<string, Flag> into)
        {
            if (!(root.TryGetValue(key, out var m) && m is Dictionary<string, object> map)) return;
            foreach (var kv in map)
                if (kv.Value is Dictionary<string, object> o)
                    into[kv.Key] = new Flag { On = o.TryGetValue("on", out var on) && on is bool b && b, T = o.TryGetValue("t", out var t) && t is double d ? (long)d : 0 };
        }

        public string ToJson()
        {
            object Write(Dictionary<string, Flag> map)
            {
                var d = new Dictionary<string, object>();
                foreach (var kv in map.OrderBy(k => k.Key, StringComparer.Ordinal))
                    d[kv.Key] = new Dictionary<string, object> { ["on"] = kv.Value.On, ["t"] = kv.Value.T };
                return d;
            }
            return Json.Write(new Dictionary<string, object> { ["follow"] = Write(Follow), ["seen"] = Write(Seen) });
        }

        public bool Same(SeriesState other) => other != null && ToJson() == other.ToJson();
        public bool IsFollowing(string id) => id != null && Follow.TryGetValue(id, out var f) && f.On;
        public bool IsSeen(string id) => id != null && Seen.TryGetValue(id, out var f) && f.On;
        public IEnumerable<string> Followed => Follow.Where(kv => kv.Value.On).OrderByDescending(kv => kv.Value.T).Select(kv => kv.Key);
        public void SetSeen(string id, bool on, long now) => Seen[id] = new Flag { On = on, T = now };

        public static SeriesState Merge(SeriesState a, SeriesState b)
        {
            var o = new SeriesState();
            foreach (var (from, to) in new[] { (a.Follow, o.Follow), (b.Follow, o.Follow), (a.Seen, o.Seen), (b.Seen, o.Seen) })
                foreach (var kv in from)
                    if (!to.TryGetValue(kv.Key, out var cur) || kv.Value.T > cur.T) to[kv.Key] = kv.Value;
            return o;
        }
    }
}
