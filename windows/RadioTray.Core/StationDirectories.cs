using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace RadioTray
{
    /// <summary>
    /// Le altre fonti di "Cerca stazioni" oltre a Radio Browser: SomaFM (canali ufficiali) e Xiph (elenco pubblico dei
    /// server Icecast). Stessa logica in src/RTRadioBrowser.m (Mac).
    /// </summary>
    public static class StationDirectories
    {
        public const string SomaFmUrl = "https://somafm.com/channels.json";
        public const string XiphUrl = "https://dir.xiph.org/yp.xml";
        /// <summary>L'elenco di Xiph (circa 9 MB) si scarica al massimo una volta al giorno.</summary>
        public static readonly TimeSpan XiphMaxAge = TimeSpan.FromHours(24);
        public const int XiphMaxResults = 300;

        private static string Str(object v) => v is string s ? s.Trim() : v is double d ? d.ToString(CultureInfo.InvariantCulture) : "";

        /// <summary>
        /// I canali di SomaFM, con la playlist di qualità più alta in MP3 (o AAC se manca). Null se non è JSON valido.
        /// </summary>
        public static List<FoundStation> SomaFmFromJson(string json)
        {
            object root;
            try { root = Json.Parse(json); }
            catch (Json.JsonException) { return null; }
            if (!(root is Dictionary<string, object> d) || !(d.TryGetValue("channels", out var c) && c is List<object> channels)) return null;
            var result = new List<FoundStation>();
            foreach (var o in channels.OfType<Dictionary<string, object>>())
            {
                object Get(string k) => o.TryGetValue(k, out var v) ? v : null;
                string id = Str(Get("id")), title = Str(Get("title"));
                if (id.Length == 0 || title.Length == 0) continue;
                var playlists = (Get("playlists") as List<object> ?? new List<object>()).OfType<Dictionary<string, object>>()
                    .Select(p => (url: Str(p.TryGetValue("url", out var u) ? u : null),
                                  format: Str(p.TryGetValue("format", out var f) ? f : null).ToLowerInvariant(),
                                  quality: Str(p.TryGetValue("quality", out var q) ? q : null).ToLowerInvariant()))
                    .Where(p => p.url.StartsWith("http", StringComparison.OrdinalIgnoreCase)).ToList();
                int Rank(string quality) => quality == "highest" ? 3 : quality == "high" ? 2 : quality == "low" ? 1 : 0;
                var best = playlists.OrderByDescending(p => Rank(p.quality)).ThenBy(p => p.format == "mp3" ? 0 : 1).FirstOrDefault();
                if (best.url == null) continue;
                result.Add(new FoundStation
                {
                    Name = "SomaFM " + title,
                    Url = best.url,
                    Country = "US",
                    Codec = best.format == "mp3" ? "MP3" : "AAC",
                    Bitrate = Rank(best.quality) == 3 ? 128 : Rank(best.quality) == 2 ? 64 : Rank(best.quality) == 1 ? 32 : 0,
                    Tags = Str(Get("genre")).Replace("|", ", "),
                    Description = Str(Get("description")),
                    Homepage = $"https://somafm.com/{id}/",
                });
            }
            return result;
        }

        /// <summary>"audio/mpeg" → "MP3" e così via.</summary>
        public static string CodecFromMime(string mime)
        {
            string m = (mime ?? "").ToLowerInvariant();
            if (m.Contains("mpeg") || m.Contains("mp3")) return "MP3";
            if (m.Contains("aac")) return "AAC";
            if (m.Contains("opus")) return "OPUS";
            if (m.Contains("ogg") || m.Contains("vorbis")) return "OGG";
            if (m.Contains("flac")) return "FLAC";
            return m.Length > 0 ? m.ToUpperInvariant() : "";
        }

        /// <summary>Le stazioni dell'elenco di Xiph (yp.xml) che hanno un indirizzo. Null se non è XML valido.</summary>
        public static List<FoundStation> XiphFromXml(string xml)
        {
            var result = new List<FoundStation>();
            var seen = new HashSet<string>();
            try
            {
                using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }))
                {
                    Dictionary<string, string> entry = null;
                    string field = null;
                    while (reader.Read())
                    {
                        switch (reader.NodeType)
                        {
                            case XmlNodeType.Element:
                                if (reader.Name == "entry") entry = new Dictionary<string, string>();
                                else if (entry != null) field = reader.IsEmptyElement ? null : reader.Name;
                                break;
                            case XmlNodeType.Text:
                            case XmlNodeType.CDATA:
                                if (entry != null && field != null)
                                    entry[field] = (entry.TryGetValue(field, out var old) ? old : "") + reader.Value;
                                break;
                            case XmlNodeType.EndElement:
                                if (reader.Name == "entry" && entry != null)
                                {
                                    Add(entry);
                                    entry = null;
                                }
                                field = null;
                                break;
                        }
                    }
                }
            }
            catch (XmlException)
            {
                return result.Count > 0 ? result : null;
            }
            return result;

            void Add(Dictionary<string, string> e)
            {
                string Get(string k) => e.TryGetValue(k, out var v) ? v.Trim() : "";
                string url = Get("listen_url"), title = Get("server_name");
                if (title.Length == 0 || !(url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    || !seen.Add(url.ToLowerInvariant())) return;
                int.TryParse(Get("bitrate"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int br);
                result.Add(new FoundStation { Name = title, Url = url, Codec = CodecFromMime(Get("server_type")), Bitrate = Math.Max(0, br), Tags = Get("genre") });
            }
        }

        private static string Fold(string s) => RadioBrowser.RemoveAccents((s ?? "").ToLowerInvariant());

        /// <summary>
        /// Ricerca locale (SomaFM e Xiph): per nome (nome e descrizione) o per genere; testo vuoto = tutte.
        /// Prima quelle che Windows sa suonare, al massimo <paramref name="limit"/>.
        /// </summary>
        public static List<FoundStation> Search(IEnumerable<FoundStation> stations, string text, bool byGenre, int limit = int.MaxValue)
        {
            var words = Fold(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var found = stations.Where(s =>
            {
                string hay = byGenre ? Fold(s.Tags) : Fold(s.Name + " " + s.Description + " " + s.Tags);
                return words.All(w => hay.Contains(w));
            });
            return found.OrderBy(s => s.Playable ? 0 : 1).Take(limit).ToList();
        }
    }

    /// <summary>Il sito di una stazione: pulizia degli indirizzi e ricerca sul web come ultima possibilità.</summary>
    public static class Homepage
    {
        // indirizzi che i server mettono di serie al posto del sito della radio
        private static readonly string[] Generic =
            { "shoutcast.com", "icecast.org", "radionomy.com", "localhost", "127.0.0.1", "example.com", "streamtheworld.com" };

        /// <summary>Un indirizzo web valido (con http:// aggiunto a "www.radio.it"), oppure null.</summary>
        public static string Clean(string url)
        {
            string u = (url ?? "").Trim();
            if (u.Length == 0) return null;
            if (u.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) u = "http://" + u;
            if (!Uri.TryCreate(u, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return null;
            string host = uri.Host.ToLowerInvariant();
            if (!host.Contains(".")) return null;
            if (Generic.Any(g => host == g || host.EndsWith("." + g, StringComparison.Ordinal))) return null;
            return u;
        }

        /// <summary>Il sito dalla risposta di Radio Browser "byurl": il primo che c'è.</summary>
        public static string FromRadioBrowserJson(string json)
        {
            var list = RadioBrowser.StationsFromJson(json);
            return list?.Select(s => s.Homepage).FirstOrDefault(h => h != null);
        }

        /// <summary>Ricerca sul web del sito: "Radio 24 radio sito ufficiale".</summary>
        public static string SearchUrl(string stationName) =>
            "https://www.google.com/search?q=" + Uri.EscapeDataString((stationName ?? "").Trim() + " radio sito ufficiale");
    }
}
