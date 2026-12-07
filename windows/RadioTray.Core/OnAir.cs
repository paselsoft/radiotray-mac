using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RadioTray
{
    /// <summary>
    /// Titoli dai servizi "in onda" delle radio che non li mandano nello stream: Deejay, Capital e m2o (GEDI),
    /// Radio Italia; programma in onda delle radio Rai dal palinsesto di RaiPlay Sound (come src/RTOnAir.m).
    /// Gli indirizzi dei siti non sono ufficiali: se cambiano, semplicemente non arriva nulla.
    /// </summary>
    public static class OnAir
    {
        /// <summary>L'indirizzo del servizio per questo stream, oppure null.</summary>
        public static string ServiceUrl(string streamUrl)
        {
            string u = (streamUrl ?? "").ToLowerInvariant();
            if (!u.Contains("msvdn.net")) return null;
            if (u.Contains("/radiodeejay/")) return "https://www.deejay.it/api/pub/v2/all/gdwc-audio-player/onair?format=json";
            if (u.Contains("/radiocapital/")) return "https://www.capital.it/api/pub/v2/all/gdwc-audio-player/onair?format=json";
            if (u.Contains("/radiom2o/")) return "https://www.m2o.it/api/pub/v2/all/gdwc-audio-player/onair?format=json";
            return null;
        }

        /// <summary>
        /// RTL 102.5 e Radiofreccia: lo stream Shoutcast manda solo il nome, ma lo stream HLS del loro lettore ufficiale
        /// porta in ogni segmento il brano (ID3 con JSON "songInfo"). Per questi indirizzi: la playlist da leggere, o null.
        /// </summary>
        public static string RtlHlsUrl(string streamUrl)
        {
            string u = (streamUrl ?? "").ToLowerInvariant().Split('?')[0].TrimEnd('/');
            // anche le versioni a bitrate diversi: "rtl-1025_48.aac", "radiofreccia.aac"…
            bool Is(string name) => System.Text.RegularExpressions.Regex.IsMatch(u, @"shoutcast\.com/" + name + @"([_.][^/]*)?$");
            if (Is("rtl-1025") || u.Contains("msvdn.net/live/s97044836/"))
                return "https://dd782ed59e2a4e86aabf6fc508674b59.msvdn.net/live/S97044836/WjpMtPyNjHwj/playlist_audio.m3u8";
            if (Is("radiofreccia") || u.Contains("msvdn.net/live/s3160845/"))
                return "https://dd782ed59e2a4e86aabf6fc508674b59.msvdn.net/live/S3160845/D6MENOraq6Qy/playlist_audio.m3u8";
            return null;
        }

        /// <summary>
        /// Dai primi byte di un segmento HLS di RTL / Radiofreccia: (titolo, artista) del brano; durante il parlato e la
        /// pubblicità il programma (artista vuoto); null se i tag non dicono niente.
        /// </summary>
        public static (string title, string artist)? SongFromRtlSegment(byte[] d, int count, out string cover)
        {
            cover = null;
            int pos = 0;
            while (pos < count)
            {
                int len = Id3.TagLength(d, pos, count - pos);
                if (len == 0) break;
                foreach (var f in Id3.Frames(d, pos, count - pos))
                {
                    var song = TrackInfo.StationSongFromData(f.Data);
                    if (song != null) { cover = song.Value.cover; return (song.Value.title, song.Value.artist); }
                    string program = RtlProgram(f.Data);
                    if (program != null) return (program, "");
                }
                pos += len;
            }
            return null;
        }

        private static string RtlProgram(byte[] data)
        {
            int first = Array.IndexOf(data, (byte)'{'), last = Array.LastIndexOf(data, (byte)'}');
            if (first < 0 || last <= first) return null;
            try
            {
                var json = Json.Parse(System.Text.Encoding.UTF8.GetString(data, first, last - first + 1)) as Dictionary<string, object>;
                var si = json != null && json.TryGetValue("songInfo", out var s) ? s as Dictionary<string, object> : null;
                var show = si != null && si.TryGetValue("show", out var sh) ? sh as Dictionary<string, object> : null;
                string name = show != null && show.TryGetValue("prg_title", out var t) ? (t as string)?.Trim() : null;
                return string.IsNullOrEmpty(name) ? null : name;
            }
            catch (Json.JsonException) { return null; }
        }

        /// <summary>Servizio "in onda" di Radio Italia: brano, artista e programma.</summary>
        public const string RadioItaliaUrl = "https://www.radioitalia.it/onAir";

        /// <summary>Lo stream di Radio Italia (Solo Musica Italiana)?</summary>
        public static bool IsRadioItalia(string streamUrl) => (streamUrl ?? "").ToLowerInvariant().Contains("radioitaliasmi");

        private static readonly Dictionary<string, string> RaiCont = new Dictionary<string, string>
        {
            ["162834"] = "rai-radio-1", ["162063"] = "rai-radio-2", ["162841"] = "rai-radio-3", ["173875"] = "rai-isoradio",
            ["8842124"] = "rai-radio-1-sport", ["173832"] = "rai-radio-3-classica", ["174078"] = "rai-radio-techete",
            ["174086"] = "rai-radio-kids", ["173799"] = "rai-radio-tutta-italiana",
        };

        private static readonly Dictionary<string, string> RaiIce = new Dictionary<string, string>
        {
            ["/1.mp3"] = "rai-radio-1", ["/2.mp3"] = "rai-radio-2", ["/3.mp3"] = "rai-radio-3", ["/6.mp3"] = "rai-isoradio",
        };

        /// <summary>Canale Rai ("rai-radio-2") per l'indirizzo dello stream, oppure null.</summary>
        public static string RaiChannel(string streamUrl)
        {
            string u = (streamUrl ?? "").ToLowerInvariant();
            if (u.Contains("icestreaming.rai.it"))
            {
                string path = u.Split('?')[0];
                foreach (var kv in RaiIce) if (path.EndsWith(kv.Key, StringComparison.Ordinal)) return kv.Value;
            }
            if (u.Contains("mediapolis.rai.it"))
            {
                int q = u.IndexOf('?');
                if (q >= 0)
                {
                    foreach (var part in u.Substring(q + 1).Split('&'))
                    {
                        int eq = part.IndexOf('=');
                        if (eq > 0 && part.Substring(0, eq) == "cont" && RaiCont.TryGetValue(part.Substring(eq + 1), out var ch)) return ch;
                    }
                }
            }
            return null;
        }

        private static TimeZoneInfo Rome()
        {
            foreach (var id in new[] { "W. Europe Standard Time", "Europe/Rome" })
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
                catch (Exception) { }
            }
            return TimeZoneInfo.Local;
        }

        /// <summary>Il palinsesto del giorno (ora italiana) di quel canale Rai su RaiPlay Sound.</summary>
        public static string RaiScheduleUrl(string channel, DateTime utcNow)
        {
            var rome = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), Rome());
            return $"https://www.raiplaysound.it/palinsesto/app/{channel}/{rome.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture)}.json";
        }

        /// <summary>Titolo del programma Rai in onda in quel momento, dal palinsesto del giorno; null se non si sa.</summary>
        public static string ProgramFromRaiJson(string json, DateTime utcNow) => ProgramInfoFromRaiJson(json, utcNow, out _);

        /// <summary>Come sopra, con l'immagine quadrata del programma su RaiPlay Sound (indirizzo completo) o null.</summary>
        public static string ProgramInfoFromRaiJson(string json, DateTime utcNow, out string cover) =>
            ProgramInfoFromRaiJson(json, utcNow, out cover, out _, out _);

        /// <summary>Come sopra, con il programma successivo e la sua ora di inizio (UTC), se il palinsesto del giorno lo contiene.</summary>
        public static string ProgramInfoFromRaiJson(string json, DateTime utcNow, out string cover, out string next, out DateTime nextStartUtc)
        {
            cover = null;
            next = null;
            nextStartUtc = default;
            Dictionary<string, object> d;
            try { d = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (d == null || !(d.TryGetValue("events", out var ev) && ev is List<object> events)) return null;
            var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
            foreach (var e in events.OfType<Dictionary<string, object>>())
            {
                if (!TryDate(e, "start_date", out var start) || !TryDate(e, "end_date", out var stop)) continue;
                if (now >= start && now < stop)
                {
                    string title = EventTitle(e);
                    if (title.Length == 0) return null;
                    // il successivo: il primo che inizia dalla fine di questo in poi
                    foreach (var f in events.OfType<Dictionary<string, object>>())
                    {
                        if (!TryDate(f, "start_date", out var fs) || fs < stop || (next != null && fs >= nextStartUtc)) continue;
                        string ft = EventTitle(f);
                        if (ft.Length == 0) continue;
                        next = ft;
                        nextStartUtc = fs;
                    }
                    string image = e.TryGetValue("images", out var im) && im is Dictionary<string, object> images &&
                                   images.TryGetValue("square", out var sq) ? sq as string : null;
                    if (string.IsNullOrEmpty(image)) image = e.TryGetValue("image", out var i1) ? i1 as string : null;
                    if (!string.IsNullOrEmpty(image) && image.StartsWith("/", StringComparison.Ordinal))
                        image = "https://www.raiplaysound.it" + (image.StartsWith("/dl/", StringComparison.Ordinal) ? "/resizegd/600x-" : "") + image;   // 600 pixel invece di 2048
                    if (!string.IsNullOrEmpty(image) && image.StartsWith("http", StringComparison.OrdinalIgnoreCase)) cover = image;
                    return title;
                }
            }
            return null;
        }

        /// <summary>
        /// Il programma Rai in onda in quel momento come pagina di RaiPlay Sound ("/programmi/radio2caterpillar.json"),
        /// dove ci sono le sue puntate; null se non si sa.
        /// </summary>
        public static string RaiProgramPathFromJson(string json, DateTime utcNow)
        {
            Dictionary<string, object> d;
            try { d = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (d == null || !(d.TryGetValue("events", out var ev) && ev is List<object> events)) return null;
            var now = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
            foreach (var e in events.OfType<Dictionary<string, object>>())
            {
                if (!TryDate(e, "start_date", out var start) || !TryDate(e, "end_date", out var stop) || now < start || now >= stop) continue;
                string path = e.TryGetValue("program", out var p) && p is Dictionary<string, object> program &&
                              program.TryGetValue("path_id", out var pid) ? pid as string : null;
                return !string.IsNullOrEmpty(path) && path.StartsWith("/programmi/", StringComparison.Ordinal) && path.EndsWith(".json", StringComparison.Ordinal) ? path : null;
            }
            return null;
        }

        private static string EventTitle(Dictionary<string, object> e)
        {
            string title = (e.TryGetValue("title", out var t) ? t as string : null)?.Trim() ?? "";
            if (title.Length == 0) title = (e.TryGetValue("name", out var n) ? n as string : null)?.Trim() ?? "";
            return title;
        }

        private static bool TryDate(Dictionary<string, object> e, string key, out DateTime utc)
        {
            utc = default;
            string s = e.TryGetValue(key, out var v) ? v as string : null;
            if (string.IsNullOrEmpty(s)) return false;
            // "2026-12-03T23:00:00+0000"
            if (!DateTimeOffset.TryParseExact(s, new[] { "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm:ssK" },
                                              CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto))
            {
                if (s.Length >= 5 && (s[s.Length - 5] == '+' || s[s.Length - 5] == '-'))
                {
                    string fixedS = s.Substring(0, s.Length - 2) + ":" + s.Substring(s.Length - 2);
                    if (!DateTimeOffset.TryParse(fixedS, CultureInfo.InvariantCulture, DateTimeStyles.None, out dto)) return false;
                }
                else return false;
            }
            utc = dto.UtcDateTime;
            return true;
        }

        /// <summary>"ESTATE" → "Estate": i titoli tutti maiuscoli diventano normali; gli altri restano come sono.</summary>
        public static string Sentence(string text)
        {
            string t = (text ?? "").Trim();
            if (t.Length == 0 || !t.Any(char.IsLetter) || t != t.ToUpperInvariant()) return t;
            string lower = t.ToLowerInvariant();
            int i = 0;
            while (i < lower.Length && !char.IsLetter(lower[i])) i++;
            return i < lower.Length ? lower.Substring(0, i) + char.ToUpperInvariant(lower[i]) + lower.Substring(i + 1) : lower;
        }

        /// <summary>
        /// Dal servizio di Radio Italia: (titolo, artista) del brano, oppure il programma (artista vuoto) se non c'è un
        /// brano; null se il JSON non va.
        /// </summary>
        public static (string title, string artist)? SongFromRadioItaliaJson(string json) => SongFromRadioItaliaJson(json, out _);

        /// <summary>Come sopra, con l'immagine del programma (solo quando non c'è un brano).</summary>
        public static (string title, string artist)? SongFromRadioItaliaJson(string json, out string cover)
        {
            cover = null;
            Dictionary<string, object> d;
            try { d = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (d == null) return null;
            string Get(string k) => (d.TryGetValue(k, out var v) ? v as string : null)?.Trim() ?? "";
            string title = Sentence(Get("title")), artist = Get("artist"), program = Get("program");
            if (title.Length > 0 && artist.Length > 0) return (title, artist);
            if (program.Length == 0) return null;
            string img = Get("image");
            if (img.StartsWith("http", StringComparison.OrdinalIgnoreCase)) cover = img;
            return (program, "");
        }

        /// <summary>Parola tutta maiuscola ("SARAH", "GLOCKENBACH,", "&amp;").</summary>
        private static bool IsUpperWord(string w)
        {
            if (w.Length == 0) return false;
            if (w == "&" || w == "X" || w == "+") return true;
            bool letter = false;
            foreach (char c in w) if (char.IsLetter(c)) { letter = true; break; }
            return letter && w == w.ToUpperInvariant() && w != w.ToLowerInvariant();
        }

        /// <summary>
        /// Dal JSON di GEDI: (titolo, artista). Il campo "title" è "Titolo del brano ARTISTA IN MAIUSCOLO";
        /// se non si sa dividere è il nome del programma (artista vuoto). Null se il JSON non va.
        /// </summary>
        public static (string title, string artist)? SongFromGediJson(string json) => SongFromGediJson(json, out _);

        /// <summary>Come sopra, con la copertina indicata dal servizio (campo "image").</summary>
        public static (string title, string artist)? SongFromGediJson(string json, out string cover)
        {
            cover = null;
            Dictionary<string, object> d;
            try { d = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (d == null) return null;
            string full = (d.TryGetValue("title", out var t) ? t as string : null)?.Trim() ?? "";
            if (full.Length == 0) return null;
            string image = d.TryGetValue("image", out var im) ? im as string ?? "" : "";
            if (image.StartsWith("http", StringComparison.OrdinalIgnoreCase)) cover = image;

            var words = full.Split(' ');
            int cut = words.Length;
            while (cut > 0 && IsUpperWord(words[cut - 1])) cut--;
            if (cut > 0 && cut < words.Length)
                return (string.Join(" ", words, 0, cut), string.Join(" ", words, cut, words.Length - cut));

            // tutto maiuscolo: si prova il nome del file della copertina, "ARTISTA_-_Titolo__AI_….jpg"
            string file = "";
            if (Uri.TryCreate(image, UriKind.Absolute, out var cu))
            {
                string path = cu.AbsolutePath;
                file = Uri.UnescapeDataString(path.Substring(path.LastIndexOf('/') + 1));
            }
            int end = file.IndexOf("__", StringComparison.Ordinal);
            if (end >= 0) file = file.Substring(0, end);
            int dash = file.IndexOf("_-_", StringComparison.Ordinal);
            if (cut == 0 && dash >= 0) return (full, file.Substring(0, dash).Replace('_', ' '));
            return (full, "");
        }
    }
}
