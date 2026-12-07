using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RadioTray
{
    /// <summary>Playlist PLS, M3U, ASX e XSPF (come src/RTPlaylistParser.m della versione Mac).</summary>
    public static class PlaylistParser
    {
        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
        public static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        private static readonly HashSet<string> AudioExtensions = new HashSet<string>
        {
            "mp3", "aac", "aacp", "m4a", "mp4", "ogg", "oga", "opus", "flac", "wav", "m3u8",
        };

        /// <summary>Testo della playlist, oppure null se i dati sono binari (audio).</summary>
        public static string TextFromData(byte[] data, int length = -1)
        {
            if (data == null) return null;
            if (length < 0) length = data.Length;
            if (length == 0) return null;
            for (int i = 0; i < Math.Min(length, 512); i++)
            {
                if (data[i] == 0) return null;
            }
            string text = null;
            // il blocco letto (4 KB) può tagliare a metà un carattere UTF-8: si riprova senza gli ultimi byte
            for (int cut = 0; cut <= 3 && text == null && length > cut; cut++)
            {
                try { text = StrictUtf8.GetString(data, 0, length - cut); } catch (ArgumentException) { }
            }
            if (text == null) text = Latin1.GetString(data, 0, length);
            if (text.StartsWith("\uFEFF", StringComparison.Ordinal)) text = text.Substring(1);
            return text;
        }

        private static List<string> Lines(string text) =>
            text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

        private static string XmlUnescape(string s) =>
            s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&").Trim();

        /// <summary>URL assoluto, oppure relativo risolto rispetto a baseUri; null se non è un URL utilizzabile.</summary>
        private static string Resolve(string candidate, Uri baseUri)
        {
            if (string.IsNullOrEmpty(candidate)) return null;
            string lower = candidate.ToLowerInvariant();
            if (lower.StartsWith("http://", StringComparison.Ordinal) || lower.StartsWith("https://", StringComparison.Ordinal) || lower.StartsWith("mms://", StringComparison.Ordinal) ||
                lower.StartsWith("rtsp://", StringComparison.Ordinal) || lower.StartsWith("icy://", StringComparison.Ordinal))
                return candidate;
            if (candidate.Contains("://")) return null;   // schema sconosciuto
            if (baseUri == null) return null;
            return Uri.TryCreate(baseUri, candidate, out var u) ? u.AbsoluteUri : null;
        }

        private static List<string> Matches(string text, string pattern)
        {
            var re = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var output = new List<string>();
            foreach (Match m in re.Matches(text))
            {
                for (int i = 1; i < m.Groups.Count; i++)
                {
                    if (m.Groups[i].Success)
                    {
                        output.Add(XmlUnescape(m.Groups[i].Value));
                        break;
                    }
                }
            }
            return output;
        }

        public static bool UrlLooksDirect(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return false;
            string path = u.AbsolutePath;
            int slash = path.LastIndexOf('/');
            string file = slash >= 0 ? path.Substring(slash + 1) : path;
            int dot = file.LastIndexOf('.');
            if (dot < 0) return false;
            return AudioExtensions.Contains(file.Substring(dot + 1).ToLowerInvariant());
        }

        private static string BareType(string contentType)
        {
            string ct = (contentType ?? "").ToLowerInvariant();
            int semi = ct.IndexOf(';');
            if (semi >= 0) ct = ct.Substring(0, semi);
            return ct.Trim();
        }

        public static bool ContentTypeIsAudio(string contentType)
        {
            string ct = BareType(contentType);
            if (ct.StartsWith("audio/", StringComparison.Ordinal))
                return !(ct.Contains("mpegurl") || ct.Contains("scpls") || ct.Contains("x-ms-wax"));
            return ct == "application/ogg" || ct == "video/mp2t" || ct == "application/aacp";
        }

        public static bool IsHls(string contentType, byte[] data, int length = -1)
        {
            if ((contentType ?? "").ToLowerInvariant().Contains("application/vnd.apple.mpegurl")) return true;
            string text = TextFromData(data, length);
            return text != null && text.Contains("#EXT-X-");
        }

        /// <summary>
        /// Gli indirizzi contenuti nella playlist; null se i dati non sono una playlist (per esempio audio o HTML),
        /// elenco vuoto se è una playlist senza voci.
        /// </summary>
        public static List<string> UrlsFromData(byte[] data, string contentType, Uri baseUri, out string format, int length = -1)
        {
            format = null;
            string ct = (contentType ?? "").ToLowerInvariant();
            string text = TextFromData(data, length);
            if (text == null) return null;
            string lower = text.ToLowerInvariant();
            var urls = new List<string>();

            if (ct.Contains("scpls") || ct.Contains("pls+xml") || lower.Contains("[playlist]"))
            {
                format = "PLS";
                foreach (var line in Lines(text))
                {
                    if (!line.ToLowerInvariant().StartsWith("file", StringComparison.Ordinal)) continue;
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string u = Resolve(line.Substring(eq + 1).Trim(), baseUri);
                    if (u != null) urls.Add(u);
                }
            }
            else if (ct.Contains("x-ms-asf") || ct.Contains("x-ms-wax") || ct.Contains("x-ms-asx") || lower.Contains("<asx"))
            {
                format = "ASX";
                foreach (var u in Matches(text, "<ref\\s+href\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)')"))
                {
                    string r = Resolve(u, baseUri);
                    if (r != null) urls.Add(r);
                }
            }
            else if (ct.Contains("xspf") || (lower.Contains("<playlist") && lower.Contains("xspf")))
            {
                format = "XSPF";
                foreach (var u in Matches(text, "<location>\\s*(.*?)\\s*</location>"))
                {
                    string r = Resolve(u, baseUri);
                    if (r != null) urls.Add(r);
                }
            }
            else
            {
                bool declared = ct.Contains("mpegurl") || ct.Contains("text/uri-list") || lower.StartsWith("#extm3u", StringComparison.Ordinal);
                bool loose = ct.StartsWith("text/", StringComparison.Ordinal) || ct.Length == 0 || ct.Contains("octet-stream");
                if (!declared && !loose) return null;
                // M3U o elenco di URL: ogni riga non commentata è un URL; se il tipo non lo dichiara,
                // tutte le righe devono essere commenti o URL (altrimenti è, per esempio, una pagina HTML)
                foreach (var line in Lines(text))
                {
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string u = Resolve(line, declared ? baseUri : null);
                    if (u != null) urls.Add(u);
                    else if (!declared) return null;
                }
                if (!declared && urls.Count == 0) return null;
                format = "M3U";
            }
            return urls.Distinct().ToList();
        }

        /// <summary>Playlist M3U estesa (UTF-8) con le stazioni: "#EXTINF:-1,Nome" e l'indirizzo.</summary>
        public static string ToM3u(IEnumerable<KeyValuePair<string, string>> stations)
        {
            var sb = new StringBuilder("#EXTM3U\r\n");
            foreach (var s in stations)
                sb.Append("#EXTINF:-1,").Append(OneLine(s.Key)).Append("\r\n").Append(OneLine(s.Value)).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>Playlist PLS (versione 2) con le stazioni.</summary>
        public static string ToPls(IEnumerable<KeyValuePair<string, string>> stations)
        {
            var sb = new StringBuilder("[playlist]\r\n");
            int n = 0;
            foreach (var s in stations)
            {
                n++;
                sb.Append($"File{n}=").Append(OneLine(s.Value)).Append("\r\n");
                sb.Append($"Title{n}=").Append(OneLine(s.Key)).Append("\r\n");
                sb.Append($"Length{n}=-1\r\n");
            }
            sb.Append($"NumberOfEntries={n}\r\nVersion=2\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// Stazioni di un file .pls / .m3u (aperto o trascinato), come stationsFromPlaylistData: della versione Mac.
        /// Le voci con lo stesso titolo (o senza titolo) sono server di riserva della stessa radio: una stazione sola.
        /// fileName: nome del file, usato come nome quando la playlist non ne ha. null se non è una playlist;
        /// problem spiega il motivo in italiano.
        /// </summary>
        public static List<PlaylistStation> StationsFromPlaylistData(byte[] data, string fileName, out string problem)
        {
            problem = null;
            string text = TextFromData(data);
            if (text == null) { problem = "Il file non è una playlist (sembra audio o un file binario)."; return null; }
            string lower = text.ToLowerInvariant();
            if (lower.Contains("#ext-x-"))
            {
                problem = "È una playlist HLS (.m3u8): va aperta con il suo indirizzo web, non come file.";
                return null;
            }
            var entries = new List<KeyValuePair<string, string>>();   // titolo, indirizzo nell'ordine del file
            if (lower.Contains("[playlist]"))
            {
                var files = new Dictionary<string, string>();
                var titles = new Dictionary<string, string>();
                var order = new List<string>();
                foreach (var line in Lines(text))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string key = line.Substring(0, eq).ToLowerInvariant();
                    string value = line.Substring(eq + 1).Trim();
                    if (key.StartsWith("file", StringComparison.Ordinal))
                    {
                        string u = Resolve(value, null);
                        if (u != null) { files[key.Substring(4)] = u; order.Add(key.Substring(4)); }
                    }
                    else if (key.StartsWith("title", StringComparison.Ordinal)) titles[key.Substring(5)] = value;
                }
                foreach (var n in order) entries.Add(new KeyValuePair<string, string>(titles.TryGetValue(n, out var t) ? t : "", files[n]));
            }
            else
            {
                string pending = "";
                foreach (var line in Lines(text))
                {
                    if (line.ToLowerInvariant().StartsWith("#extinf", StringComparison.Ordinal))
                    {
                        int comma = line.IndexOf(',');
                        pending = comma < 0 ? "" : line.Substring(comma + 1);
                        continue;
                    }
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string u = Resolve(line, null);
                    if (u == null) continue;
                    entries.Add(new KeyValuePair<string, string>(pending, u));
                    pending = "";
                }
                if (entries.Count == 0)
                {
                    // forse ASX o XSPF: gli indirizzi senza titoli
                    foreach (var u in UrlsFromData(data, null, null, out _) ?? new List<string>()) entries.Add(new KeyValuePair<string, string>("", u));
                }
            }
            if (entries.Count == 0) { problem = "Nel file non c'è nessun indirizzo web di una radio."; return null; }

            var result = new List<PlaylistStation>();
            string fallback = NameFromFileName(fileName);
            foreach (var e in entries)
            {
                string title = Regex.Replace(e.Key.Trim(), "^\\(#\\d+[^)]*\\)\\s*", "").Trim();
                string tl = title.ToLowerInvariant();
                if (tl.StartsWith("http://", StringComparison.Ordinal) || tl.StartsWith("https://", StringComparison.Ordinal)) title = "";
                string name = title.Length > 0 ? title : (result.Count > 0 ? result[0].Name : fallback);
                var same = result.FirstOrDefault(r => r.Name == name);
                if (same != null)
                {
                    if (same.Url != e.Value && !same.Mirrors.Contains(e.Value)) same.Mirrors.Add(e.Value);
                    continue;
                }
                result.Add(new PlaylistStation { Name = name, Url = e.Value });
            }
            return result;
        }

        private static string NameFromFileName(string fileName)
        {
            string n = fileName ?? "";
            n = n.Substring(n.LastIndexOfAny(new[] { '/', '\\' }) + 1);   // anche C:\… quando i test girano su Linux
            if (n.LastIndexOf('.') > 0) n = n.Substring(0, n.LastIndexOf('.'));
            n = n.Replace('_', ' ').Replace('-', ' ');
            n = Regex.Replace(n, " {2,}", " ").Trim();
            return n.Length > 0 ? n : "Stazione importata";
        }

        /// <summary>
        /// L'indirizzo web in un testo trascinato o incollato (un link dal browser, anche "<https://…>" o con altre righe):
        /// il primo http/https; null se non c'è.
        /// </summary>
        public static string LinkFromText(string text)
        {
            foreach (var raw in Lines(text ?? ""))
            {
                string line = raw.Trim().Trim('<', '>', '"', '\'').Trim();
                string lower = line.ToLowerInvariant();
                if (!(lower.StartsWith("http://", StringComparison.Ordinal) || lower.StartsWith("https://", StringComparison.Ordinal))) continue;
                int space = line.IndexOfAny(new[] { ' ', '\t' });
                if (space > 0) line = line.Substring(0, space);
                if (Uri.TryCreate(line, UriKind.Absolute, out var uri) && uri.Host.Length > 0) return line;
            }
            return null;
        }

        /// <summary>I file che si possono trascinare o aprire come playlist.</summary>
        public static bool IsPlaylistFileName(string fileName)
        {
            string ext = System.IO.Path.GetExtension(fileName ?? "").ToLowerInvariant();
            return ext == ".pls" || ext == ".m3u" || ext == ".m3u8" || ext == ".xspf" || ext == ".asx";
        }

        private static string OneLine(string s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
    }

    /// <summary>Una stazione letta da un file .pls / .m3u.</summary>
    public sealed class PlaylistStation
    {
        public string Name;
        public string Url;
        public List<string> Mirrors = new List<string>();
    }
}
