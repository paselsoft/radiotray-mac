using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RadioTray
{
    /// <summary>
    /// Sincronizzazione di bookmarks.json fra più computer attraverso un Gist segreto di GitHub.
    /// Unione "a tre vie": si confrontano l'elenco di questo computer e quello su GitHub con l'ultimo elenco
    /// sincronizzato (la base), così le aggiunte di entrambi restano e le eliminazioni valgono ovunque.
    /// Una stazione è riconosciuta da gruppo + nome. I loghi presi da un file del computer ("image" con un
    /// percorso locale) restano solo su quel computer. Stessa logica in src/RTBookmarksSync.m (Mac).
    /// </summary>
    public static class BookmarksSync
    {
        public const string GistFileName = "radiotray-bookmarks.json";
        /// <summary>Secondo file dello stesso Gist: i brani preferiti, condivisi anche con il sito dei palinsesti.</summary>
        public const string TracksFileName = "radiotray-brani.json";
        /// <summary>Posizioni, ascoltate e coda dei podcast, condivise con il sito dei podcast.</summary>
        public const string PodcastFileName = "radiotray-podcast.json";
        /// <summary>Serie seguite ed episodi visti, condivisi con il sito delle serie TV.</summary>
        public const string SeriesFileName = "radiotray-serie.json";
        public const string GistDescription = "RadioTray: elenco delle stazioni (sincronizzazione fra i computer)";

        /// <summary>Un'immagine che vale solo su questo computer: un percorso di file, non un indirizzo web.</summary>
        public static bool IsLocalImage(object v) =>
            v is string s && !s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        private static Dictionary<string, object> CopyShared(Dictionary<string, object> d, bool withStations)
        {
            var c = new Dictionary<string, object>();
            foreach (var kv in d)
            {
                if (kv.Key == "image" && (kv.Value == null || IsLocalImage(kv.Value))) continue;
                if (kv.Key == "stations")
                {
                    if (withStations)
                        c["stations"] = (kv.Value as List<object> ?? new List<object>()).OfType<Dictionary<string, object>>()
                                        .Select(s => (object)CopyShared(s, false)).ToList();
                    continue;
                }
                c[kv.Key] = DeepCopy(kv.Value);
            }
            return c;
        }

        private static object DeepCopy(object v)
        {
            if (v is Dictionary<string, object> d) return d.ToDictionary(kv => kv.Key, kv => DeepCopy(kv.Value));
            if (v is List<object> l) return l.Select(DeepCopy).ToList();
            return v;
        }

        /// <summary>L'elenco come va su GitHub: senza i loghi locali.</summary>
        public static List<object> Shared(List<object> doc) =>
            (doc ?? new List<object>()).OfType<Dictionary<string, object>>().Select(g => (object)CopyShared(g, true)).ToList();

        /// <summary>Testo JSON compatto con le chiavi in ordine: due elenchi uguali danno lo stesso testo.</summary>
        public static string Canonical(object v)
        {
            var sb = new StringBuilder();
            WriteCanonical(sb, v);
            return sb.ToString();
        }

        private static void WriteCanonical(StringBuilder sb, object v)
        {
            switch (v)
            {
                case null: sb.Append("null"); break;
                case bool b: sb.Append(b ? "true" : "false"); break;
                case string s: sb.Append(Json.Write(s).TrimEnd('\n')); break;
                case double d: sb.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
                case Dictionary<string, object> o:
                    sb.Append('{');
                    bool first = true;
                    foreach (var k in o.Keys.OrderBy(k => k, StringComparer.Ordinal))
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        sb.Append(Json.Write(k).TrimEnd('\n')).Append(':');
                        WriteCanonical(sb, o[k]);
                    }
                    sb.Append('}');
                    break;
                case List<object> l:
                    sb.Append('[');
                    for (int i = 0; i < l.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        WriteCanonical(sb, l[i]);
                    }
                    sb.Append(']');
                    break;
                default: sb.Append(Json.Write(v).TrimEnd('\n')); break;
            }
        }

        public static bool SameList(List<object> a, List<object> b) => Canonical(Shared(a)) == Canonical(Shared(b));

        // --- lettura per l'unione ---

        private static string GroupName(Dictionary<string, object> g) => (g.TryGetValue("group", out var v) ? v as string ?? "" : "").Trim();
        private static string StationName(Dictionary<string, object> s) => (s.TryGetValue("name", out var v) ? v as string ?? "" : "").Trim();
        private static string StationUrl(Dictionary<string, object> s) => (s.TryGetValue("url", out var v) ? v as string ?? "" : "").Trim();
        private static IEnumerable<Dictionary<string, object>> StationsOf(Dictionary<string, object> g) =>
            ((g.TryGetValue("stations", out var v) ? v as List<object> : null) ?? new List<object>()).OfType<Dictionary<string, object>>();
        private static string Key(string group, string station) => group + "\t" + station;

        private sealed class View
        {
            public readonly List<string> GroupOrder = new List<string>();
            public readonly Dictionary<string, Dictionary<string, object>> GroupMeta = new Dictionary<string, Dictionary<string, object>>();
            public readonly Dictionary<string, List<string>> StationOrder = new Dictionary<string, List<string>>();
            public readonly Dictionary<string, Dictionary<string, object>> Stations = new Dictionary<string, Dictionary<string, object>>();

            public View(List<object> doc)
            {
                foreach (var g in Shared(doc).OfType<Dictionary<string, object>>())
                {
                    string name = GroupName(g);
                    if (name.Length == 0 || GroupMeta.ContainsKey(name)) continue;
                    var stations = g.TryGetValue("stations", out var sv) ? sv as List<object> : null;
                    var meta = new Dictionary<string, object>(g);
                    meta.Remove("stations");
                    GroupOrder.Add(name);
                    GroupMeta[name] = meta;
                    var order = new List<string>();
                    StationOrder[name] = order;
                    foreach (var s in (stations ?? new List<object>()).OfType<Dictionary<string, object>>())
                    {
                        string sn = StationName(s), key = Key(name, sn);
                        if (sn.Length == 0 || Stations.ContainsKey(key)) continue;
                        order.Add(sn);
                        Stations[key] = s;
                    }
                }
            }

            public List<string> Order(string group) => StationOrder.TryGetValue(group, out var l) ? l : new List<string>();
        }

        /// <summary>Scelta fra base, locale e remoto per un elemento (null = non c'è o eliminato).</summary>
        private static T Resolve<T>(T b, T l, T r, bool localWins) where T : class
        {
            string cb = b == null ? null : Canonical(b), cl = l == null ? null : Canonical(l), cr = r == null ? null : Canonical(r);
            if (b == null)
            {
                if (l != null && r != null) return cl == cr || localWins ? l : r;
                return l ?? r;
            }
            if (l == null && r == null) return null;
            if (l == null) return cr == cb ? null : r;    // eliminato qui; se su GitHub è cambiato, resta
            if (r == null) return cl == cb ? null : l;    // eliminato altrove; se qui è cambiato, resta
            if (cl == cb) return r;
            if (cr == cb) return l;
            return localWins ? l : r;                      // cambiato in tutti e due: vince il più recente
        }

        /// <summary>
        /// Ordine unito: si parte da quello che ha cambiato l'ordine (di solito questo computer) e si inseriscono
        /// gli elementi nuovi dell'altro dopo quello che li precede.
        /// </summary>
        private static List<string> MergeOrder(List<string> b, List<string> l, List<string> r, ICollection<string> keep)
        {
            var bSet = new HashSet<string>(b);
            var rInB = r.Where(bSet.Contains).ToList();
            var bInR = b.Where(new HashSet<string>(r).Contains).ToList();
            bool remoteReordered = !rInB.SequenceEqual(bInR);
            var primary = remoteReordered ? r : l;
            var secondary = remoteReordered ? l : r;
            var result = primary.Where(keep.Contains).Distinct().ToList();
            string previous = null;
            bool first = true;
            foreach (var item in secondary)
            {
                if (keep.Contains(item) && !result.Contains(item))
                {
                    // dopo quello che lo precede; senza un precedente, in cima solo se era il primo, se no in fondo
                    int at = previous != null ? result.IndexOf(previous) + 1 : first ? 0 : result.Count;
                    result.Insert(at, item);
                }
                if (result.Contains(item)) previous = item;
                first = false;
            }
            foreach (var item in keep) if (!result.Contains(item)) result.Add(item);
            return result;
        }

        private static string UrlKey(string url)
        {
            string u = (url ?? "").ToLowerInvariant();
            if (u.StartsWith("https://", StringComparison.Ordinal)) u = u.Substring(8);
            else if (u.StartsWith("http://", StringComparison.Ordinal)) u = u.Substring(7);
            return u.TrimEnd('/');
        }

        /// <summary>
        /// Unisce l'elenco di questo computer con quello su GitHub. <paramref name="baseDoc"/> è l'ultimo elenco
        /// sincronizzato (null alla prima sincronizzazione: si tengono tutte e due, senza doppioni di indirizzo).
        /// <paramref name="localWins"/>: chi vince se la stessa stazione è cambiata in tutti e due i posti.
        /// Il risultato è senza loghi locali (vedi <see cref="WithLocalImages"/>).
        /// </summary>
        public static List<object> Merge(List<object> baseDoc, List<object> local, List<object> remote, bool localWins)
        {
            var B = new View(baseDoc ?? new List<object>());
            var L = new View(local);
            var R = new View(remote);

            // stazioni
            var stations = new Dictionary<string, Dictionary<string, object>>();
            var localUrls = new HashSet<string>(L.Stations.Values.Select(s => UrlKey(StationUrl(s))));
            foreach (var key in L.Stations.Keys.Concat(R.Stations.Keys).Concat(B.Stations.Keys).Distinct())
            {
                B.Stations.TryGetValue(key, out var b);
                L.Stations.TryGetValue(key, out var l);
                R.Stations.TryGetValue(key, out var r);
                // prima sincronizzazione: una stazione che qui c'è già con un altro nome o in un altro gruppo non si raddoppia
                if (baseDoc == null && l == null && r != null && localUrls.Contains(UrlKey(StationUrl(r)))) continue;
                var v = Resolve(b, l, r, localWins);
                if (v != null) stations[key] = v;
            }

            // gruppi: restano se non sono stati eliminati o se contengono ancora stazioni
            var groups = new Dictionary<string, Dictionary<string, object>>();
            foreach (var name in L.GroupOrder.Concat(R.GroupOrder).Concat(B.GroupOrder).Distinct())
            {
                B.GroupMeta.TryGetValue(name, out var b);
                L.GroupMeta.TryGetValue(name, out var l);
                R.GroupMeta.TryGetValue(name, out var r);
                var v = Resolve(b, l, r, localWins);
                bool hasStations = stations.Keys.Any(k => k.StartsWith(name + "\t", StringComparison.Ordinal));
                if (v == null && hasStations) v = l ?? r ?? b ?? new Dictionary<string, object> { ["group"] = name };
                if (v != null) groups[name] = v;
            }

            var result = new List<object>();
            foreach (var name in MergeOrder(B.GroupOrder, L.GroupOrder, R.GroupOrder, groups.Keys))
            {
                var g = (Dictionary<string, object>)DeepCopy(groups[name]);
                var keep = stations.Keys.Where(k => k.StartsWith(name + "\t", StringComparison.Ordinal))
                                   .Select(k => k.Substring(name.Length + 1)).ToList();
                g["stations"] = MergeOrder(B.Order(name), L.Order(name), R.Order(name), keep)
                                .Select(sn => DeepCopy(stations[Key(name, sn)])).ToList();
                result.Add(g);
            }
            return result;
        }

        /// <summary>Rimette nell'elenco unito i loghi locali di questo computer (stesso gruppo e nome).</summary>
        public static List<object> WithLocalImages(List<object> merged, List<object> local)
        {
            var groupImages = new Dictionary<string, object>();
            var stationImages = new Dictionary<string, object>();
            foreach (var g in (local ?? new List<object>()).OfType<Dictionary<string, object>>())
            {
                string gn = GroupName(g);
                if (g.TryGetValue("image", out var gi) && IsLocalImage(gi) && !groupImages.ContainsKey(gn)) groupImages[gn] = gi;
                foreach (var s in StationsOf(g))
                {
                    string key = Key(gn, StationName(s));
                    if (s.TryGetValue("image", out var si) && IsLocalImage(si) && !stationImages.ContainsKey(key)) stationImages[key] = si;
                }
            }
            var result = (List<object>)DeepCopy(merged);
            foreach (var g in result.OfType<Dictionary<string, object>>())
            {
                string gn = GroupName(g);
                if (!g.ContainsKey("image") && groupImages.TryGetValue(gn, out var gi)) g["image"] = gi;
                foreach (var s in StationsOf(g))
                    if (!s.ContainsKey("image") && stationImages.TryGetValue(Key(gn, StationName(s)), out var si)) s["image"] = si;
            }
            return result;
        }

        /// <summary>"2 stazioni nuove, 1 eliminata" fra due elenchi; "elenco riordinato o modificato" se cambia altro.</summary>
        public static string DescribeChanges(List<object> before, List<object> after)
        {
            var a = new View(before).Stations;
            var b = new View(after).Stations;
            int added = b.Keys.Count(k => !a.ContainsKey(k)), removed = a.Keys.Count(k => !b.ContainsKey(k));
            int changed = b.Keys.Count(k => a.ContainsKey(k) && Canonical(a[k]) != Canonical(b[k]));
            var parts = new List<string>();
            if (added > 0) parts.Add(added == 1 ? "1 stazione nuova" : $"{added} stazioni nuove");
            if (removed > 0) parts.Add(removed == 1 ? "1 eliminata" : $"{removed} eliminate");
            if (changed > 0) parts.Add(changed == 1 ? "1 modificata" : $"{changed} modificate");
            if (parts.Count == 0) return SameList(before, after) ? null : "elenco riordinato";
            return string.Join(", ", parts);
        }
        // --- Gist di GitHub ---

        public const string ApiGists = "https://api.github.com/gists";
        /// <summary>Pagina di GitHub per creare la chiave, con il solo permesso "gist" già scelto.</summary>
        public const string NewTokenUrl = "https://github.com/settings/tokens/new?scopes=gist&description=RadioTray%20-%20sincronizzazione%20stazioni";

        public sealed class GistInfo
        {
            public string Id, HtmlUrl, UpdatedAt, Content, RawUrl;
            public bool Truncated;
            /// <summary>Il file dei brani preferiti (null se non c'è ancora).</summary>
            public string TracksContent, TracksRawUrl;
            public bool TracksTruncated;
            /// <summary>Il file dei podcast (null se non c'è ancora).</summary>
            public string PodcastContent, PodcastRawUrl;
            public bool PodcastTruncated;
            /// <summary>Il file delle serie TV (null se non c'è ancora).</summary>
            public string SeriesContent, SeriesRawUrl;
            public bool SeriesTruncated;
        }

        /// <summary>Un Gist come lo restituisce l'API; Content è null se il file delle stazioni non c'è.</summary>
        public static GistInfo ParseGist(string json)
        {
            if (!(Json.Parse(json) is Dictionary<string, object> d)) return null;
            string S(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) ? v as string : null;
            var g = new GistInfo { Id = S(d, "id"), HtmlUrl = S(d, "html_url"), UpdatedAt = S(d, "updated_at") };
            if (d.TryGetValue("files", out var f) && f is Dictionary<string, object> files)
            {
                if (files.TryGetValue(GistFileName, out var fv) && fv is Dictionary<string, object> file)
                {
                    g.Content = S(file, "content");
                    g.RawUrl = S(file, "raw_url");
                    g.Truncated = file.TryGetValue("truncated", out var t) && t is bool tb && tb;
                }
                if (files.TryGetValue(TracksFileName, out var tv) && tv is Dictionary<string, object> tracks)
                {
                    g.TracksContent = S(tracks, "content");
                    g.TracksRawUrl = S(tracks, "raw_url");
                    g.TracksTruncated = tracks.TryGetValue("truncated", out var t2) && t2 is bool tb2 && tb2;
                }
                if (files.TryGetValue(PodcastFileName, out var pv) && pv is Dictionary<string, object> pod)
                {
                    g.PodcastContent = S(pod, "content");
                    g.PodcastRawUrl = S(pod, "raw_url");
                    g.PodcastTruncated = pod.TryGetValue("truncated", out var t3) && t3 is bool tb3 && tb3;
                }
                if (files.TryGetValue(SeriesFileName, out var sv) && sv is Dictionary<string, object> ser)
                {
                    g.SeriesContent = S(ser, "content");
                    g.SeriesRawUrl = S(ser, "raw_url");
                    g.SeriesTruncated = ser.TryGetValue("truncated", out var t4) && t4 is bool tb4 && tb4;
                }
            }
            return g.Id == null ? null : g;
        }

        /// <summary>
        /// Nell'elenco dei Gist dell'utente, quello di RadioTray: con il file delle stazioni, oppure (creato dal sito)
        /// solo con quello dei brani.
        /// </summary>
        public static string FindGistId(string listJson)
        {
            if (!(Json.Parse(listJson) is List<object> list)) return null;
            string tracksOnly = null;
            foreach (var o in list.OfType<Dictionary<string, object>>())
            {
                if (!(o.TryGetValue("files", out var f) && f is Dictionary<string, object> files)) continue;
                string id = o.TryGetValue("id", out var v) ? v as string : null;
                if (files.ContainsKey(GistFileName)) return id;
                if ((files.ContainsKey(TracksFileName) || files.ContainsKey(PodcastFileName) || files.ContainsKey(SeriesFileName)) && tracksOnly == null) tracksOnly = id;
            }
            return tracksOnly;
        }

        /// <summary>Corpo JSON per creare (POST, segreto) o aggiornare (PATCH) il Gist.</summary>
        public static string GistBody(string content, bool create) => GistBody(content, null, create);

        /// <summary>Come sopra, con anche il file dei brani preferiti (null: non si tocca).</summary>
        public static string GistBody(string content, string tracksContent, bool create) => GistBody(content, tracksContent, null, create);

        /// <summary>Come sopra, con anche il file dei podcast (null: non si tocca).</summary>
        public static string GistBody(string content, string tracksContent, string podcastContent, bool create) =>
            GistBody(content, tracksContent, podcastContent, null, create);

        /// <summary>Come sopra, con anche il file delle serie TV (null: non si tocca).</summary>
        public static string GistBody(string content, string tracksContent, string podcastContent, string seriesContent, bool create)
        {
            var files = new Dictionary<string, object>();
            if (content != null) files[GistFileName] = new Dictionary<string, object> { ["content"] = content };
            if (tracksContent != null) files[TracksFileName] = new Dictionary<string, object> { ["content"] = tracksContent };
            if (podcastContent != null) files[PodcastFileName] = new Dictionary<string, object> { ["content"] = podcastContent };
            if (seriesContent != null) files[SeriesFileName] = new Dictionary<string, object> { ["content"] = seriesContent };
            var d = new Dictionary<string, object> { ["files"] = files };
            if (create)
            {
                d["description"] = GistDescription;
                d["public"] = false;
            }
            return Json.Write(d);
        }

        /// <summary>Messaggio per l'utente da una risposta di errore dell'API di GitHub.</summary>
        public static string ApiError(int status, string body)
        {
            string message = null;
            try { if (Json.Parse(body ?? "") is Dictionary<string, object> d && d.TryGetValue("message", out var m)) message = m as string; } catch (Json.JsonException) { }
            switch (status)
            {
                case 401: return "La chiave di GitHub non è valida o è scaduta: creane una nuova";
                case 403: return message != null && message.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0
                        ? "GitHub chiede di aspettare un po' (troppe richieste)"
                        : "La chiave di GitHub non ha il permesso \"gist\"";
                case 404: return "L'elenco su GitHub non c'è più";
                default: return $"GitHub risponde HTTP {status}" + (message != null ? ": " + message : "");
            }
        }

        /// <summary>
        /// Salvataggio dall'editor: se intanto il file è cambiato (è arrivata una sincronizzazione), le modifiche fatte qui si uniscono
        /// a quelle, invece di cancellarle. Testi di quando si è aperto l'editor, modificato e attuale; restituisce quello da scrivere.
        /// </summary>
        public static string MergeEdited(string opened, string edited, string current)
        {
            if (current == null || current == opened) return edited;
            try
            {
                if (!(Json.Parse(opened) is List<object> before) || !(Json.Parse(edited) is List<object> mine) || !(Json.Parse(current) is List<object> now)) return edited;
                return Json.Write(WithLocalImages(Merge(before, mine, now, true), mine));
            }
            catch (Json.JsonException) { return edited; }
        }

        /// <summary>"2025-01-31T10:00:00Z" → ora UTC, oppure null.</summary>
        public static DateTime? ParseTime(string iso) =>
            DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : (DateTime?)null;
    }
}
