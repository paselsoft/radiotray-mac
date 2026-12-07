using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RadioTray
{
    /// <summary>Un programma radio: nome, conduttore, giorni (lunedì = bit 0 … domenica = bit 6) e fasce orarie.</summary>
    public sealed class Show
    {
        public string Name = "";
        public string Host = "";      // "Giuseppe Cruciani" (si mostra "con …")
        public string Group = "";     // stazione dell'elenco (palinsesto personale)
        public string Station = "";
        public int Days = Alarm.Weekdays;
        public string Slots = "";     // "12:15-13:00, 23:10-24:00"
        public string Image;          // foto (percorso), facoltativa
        public string Cover;          // immagine dal sito della radio (indirizzo), per il programma che manda il servizio
        public bool BuiltIn;          // dal palinsesto già pronto (palinsesti.json), non personale
        public bool FromService;      // arriva dal servizio della radio (Rai, Radio Italia): non si può seguire
        public string Podcast = "";   // palinsesto già pronto: nome del podcast se diverso dal programma, "-" se non c'è
        public string Publisher = ""; // palinsesto già pronto: editore su Apple Podcasts ("Radio 24"), per la copertina
        public string PresetCover;    // palinsesto già pronto: foto del programma (campo "cover", indirizzo)

        /// <summary>"con Giuseppe Cruciani", oppure "in onda adesso" (come sul Mac).</summary>
        public string Subtitle => Host.Length > 0 ? "con " + Host : "in onda adesso";

        public Show Clone() => (Show)MemberwiseClone();
    }

    /// <summary>
    /// Palinsesto personale (gli stessi dati della versione per Mac, src/RTShows.m) e palinsesti già pronti delle radio che
    /// non mandano titoli né nome del programma (resources/palinsesti.json), riconosciute dall'indirizzo dello stream.
    /// </summary>
    public static class Shows
    {
        private static int Minutes(string hhmm)
        {
            var p = hhmm.Trim().Split(':', '.');
            if (p.Length != 2) return -1;
            string h = p[0], m = p[1];
            if (h.Length == 0 || h.Length > 2 || m.Length != 2 || !h.All(char.IsDigit) || !m.All(char.IsDigit)) return -1;
            int hours = int.Parse(h, CultureInfo.InvariantCulture), minutes = int.Parse(m, CultureInfo.InvariantCulture);
            if (minutes > 59 || hours > 24 || (hours == 24 && minutes > 0)) return -1;
            return hours * 60 + minutes;
        }

        /// <summary>"12:15-13:00, 23:10-24:00" → [(735, 780), (1390, 1440)] in minuti dalla mezzanotte; null se non valido.</summary>
        public static List<(int start, int end)> SlotsFromString(string text)
        {
            var output = new List<(int, int)>();
            foreach (var part in (text ?? "").Split(',', ';'))
            {
                string t = part.Trim();
                if (t.Length == 0) continue;
                var range = t.Split('-', '–');
                if (range.Length != 2) return null;
                int a = Minutes(range[0]), b = Minutes(range[1]);
                if (a < 0 || b < 0 || a == b || a >= 1440) return null;
                output.Add((a, b));
            }
            return output.Count > 0 ? output : null;
        }

        /// <summary>La fascia in onda adesso (minuti di fine compresi), oppure null.</summary>
        public static int? EndIfOnAir(Show show, DateTime now)
        {
            var slots = SlotsFromString(show.Slots);
            if (slots == null) return null;
            int minute = now.Hour * 60 + now.Minute;
            int today = Alarm.DayBit(now), yesterday = Alarm.DayBit(now.AddDays(-1));
            foreach (var (a, b) in slots)
            {
                if (a < b)
                {
                    if ((show.Days & today) != 0 && minute >= a && minute < b) return b;
                }
                else if (((show.Days & today) != 0 && minute >= a) || ((show.Days & yesterday) != 0 && minute < b))
                {
                    return b;   // passa la mezzanotte: la sera del giorno scelto e le prime ore del giorno dopo
                }
            }
            return null;
        }

        /// <summary>La fascia in onda adesso (minuti di inizio e di fine), oppure null.</summary>
        public static (int start, int end)? SlotOnAir(Show show, DateTime now)
        {
            var slots = SlotsFromString(show?.Slots ?? "");
            if (slots == null) return null;
            int minute = now.Hour * 60 + now.Minute;
            int today = Alarm.DayBit(now), yesterday = Alarm.DayBit(now.AddDays(-1));
            foreach (var (a, b) in slots)
            {
                if (a < b ? (show.Days & today) != 0 && minute >= a && minute < b
                          : ((show.Days & today) != 0 && minute >= a) || ((show.Days & yesterday) != 0 && minute < b))
                    return (a, b);
            }
            return null;
        }

        /// <summary>"21:00–22:00 · mancano 55 min" del programma in onda; null se non è in onda.</summary>
        public static string DescribeTimes(Show show, DateTime now)
        {
            var slot = SlotOnAir(show, now);
            if (slot == null) return null;
            var (a, b) = slot.Value;
            int minute = now.Hour * 60 + now.Minute;
            int left = ((b % 1440) - minute + 1440) % 1440;
            if (left == 0) left = 1440;
            string Hm(int m) => $"{m / 60 % 24:00}:{m % 60:00}";
            return $"{Hm(a)}–{Hm(b)} · mancano {left} min";
        }

        /// <summary>
        /// Il primo programma che inizia dopo <paramref name="now"/>, nelle prossime 24 ore (con l'ora di inizio),
        /// oppure null.
        /// </summary>
        public static Show Next(IEnumerable<Show> shows, DateTime now, out DateTime start)
        {
            start = default;
            Show best = null;
            foreach (var show in shows)
            {
                var slots = SlotsFromString(show.Slots);
                if (slots == null) continue;
                for (int offset = 0; offset <= 1; offset++)
                {
                    var day = now.Date.AddDays(offset);
                    if ((show.Days & Alarm.DayBit(day)) == 0) continue;
                    foreach (var (a, _) in slots)
                    {
                        var t = day.AddMinutes(a);
                        if (t <= now || t > now.AddHours(24)) continue;
                        if (best == null || t < start) { best = show; start = t; }
                    }
                }
            }
            return best;
        }

        /// <summary>
        /// Chiave di un programma seguito, uguale su Mac e Windows: "gruppo\tstazione\tnome"; per i palinsesti già pronti
        /// il gruppo è vuoto e la stazione è il nome della radio ("\tRadio 24\tLa Zanzara").
        /// </summary>
        public static string FollowKey(Show s) => (s.BuiltIn ? "" : s.Group) + "\t" + s.Station + "\t" + s.Name;

        /// <summary>"La Zanzara (Radio 24)" dalla chiave.</summary>
        public static string FollowLabel(string key)
        {
            var p = (key ?? "").Split('\t');
            return p.Length == 3 ? $"{p[2]} ({p[1]})" : key;
        }

        /// <summary>I programmi che iniziano oggi, in ordine di orario (minuti dalla mezzanotte).</summary>
        public static List<(int minute, Show show)> Today(IEnumerable<Show> shows, DateTime date)
        {
            int bit = Alarm.DayBit(date);
            var list = new List<(int, Show)>();
            foreach (var show in shows)
            {
                if ((show.Days & bit) == 0) continue;
                foreach (var (a, _) in SlotsFromString(show.Slots) ?? new List<(int, int)>()) list.Add((a, show));
            }
            return list.OrderBy(x => x.Item1).ToList();
        }

        /// <summary>
        /// I programmi seguiti per cui è ora di avvisare: iniziano entro <paramref name="leadMinutes"/> minuti (o sono
        /// iniziati da meno di un minuto). Chi chiama ricorda quelli già avvisati (chiave e ora di inizio).
        /// </summary>
        public static List<(Show show, DateTime start)> DueAlerts(IEnumerable<Show> shows, ICollection<string> followed, DateTime now, int leadMinutes)
        {
            var due = new List<(Show, DateTime)>();
            foreach (var show in shows)
            {
                if (!followed.Contains(FollowKey(show))) continue;
                if (Next(new[] { show }, now.AddMinutes(-1), out DateTime start) != null && start.AddMinutes(-leadMinutes) <= now) due.Add((show, start));
            }
            return due;
        }

        /// <summary>"Tra 5 minuti su Radio 24", "Tra 1 minuto…", "Ora su Radio 24".</summary>
        public static string DescribeAlert(string station, DateTime start, DateTime now)
        {
            int minutes = (int)Math.Ceiling((start - now).TotalMinutes);
            return minutes <= 0 ? $"Ora su {station}" : minutes == 1 ? $"Tra 1 minuto su {station}" : $"Tra {minutes} minuti su {station}";
        }

        /// <summary>"A seguire alle 20:00: La Zanzara", oppure "Domani alle 6:00: …" se inizia il giorno dopo.</summary>
        public static string DescribeNext(string name, DateTime start, DateTime now) =>
            (start.Date > now.Date ? "Domani alle " : "A seguire alle ") + start.ToString("H:mm", CultureInfo.InvariantCulture) + ": " + name;

        /// <summary>Il programma del palinsesto personale in onda su quella stazione, oppure null.</summary>
        public static Show OnAir(IEnumerable<Show> shows, string group, string station, DateTime now) =>
            shows.FirstOrDefault(s => s.Group == group && s.Station == station && EndIfOnAir(s, now).HasValue);

        /// <summary>Il programma in onda in un palinsesto già pronto (senza guardare la stazione), oppure null.</summary>
        public static Show OnAir(IEnumerable<Show> shows, DateTime now) => shows.FirstOrDefault(s => EndIfOnAir(s, now).HasValue);

        public sealed class Radio
        {
            public string Name;
            public List<string> Match = new List<string>();
            public string Source;
            public string Updated;
            public List<Show> Shows = new List<Show>();
            /// <summary>Frequenze FM: "RM" (provincia) o "RM-città" → MHz, la prima è la principale.</summary>
            public Dictionary<string, List<string>> Fm = new Dictionary<string, List<string>>();
        }

        /// <summary>Luoghi per cui ci sono le frequenze FM (Preferenze): codice e nome.</summary>
        public static readonly (string code, string name)[] FmPlaces =
        {
            ("RM-città", "Roma (città)"), ("RM", "Provincia di Roma"), ("SI-città", "Siena (città)"), ("SI", "Provincia di Siena"),
        };

        /// <summary>
        /// Le frequenze FM della radio nel luogo scelto ("RM-città", "SI"…): prima quelle del luogo, altrimenti quelle della
        /// città o della provincia corrispondente. null se la radio non ne ha. inProvince: vengono dalla provincia, non dalla città.
        /// </summary>
        public static List<string> FmFor(Radio radio, string place, out bool fromOther)
        {
            fromOther = false;
            if (radio == null || string.IsNullOrEmpty(place)) return null;
            if (radio.Fm.TryGetValue(place, out var f) && f.Count > 0) return f;
            string other = place.EndsWith("-città", StringComparison.Ordinal) ? place.Substring(0, place.Length - 6) : place + "-città";
            if (radio.Fm.TryGetValue(other, out f) && f.Count > 0) { fromOther = true; return f; }
            return null;
        }

        /// <summary>"FM 90.3" oppure "FM 90.3 (anche 96.5, 101)".</summary>
        public static string DescribeFm(List<string> freqs, bool withOthers)
        {
            if (freqs == null || freqs.Count == 0) return null;
            string text = "FM " + freqs[0];
            if (withOthers && freqs.Count > 1) text += " (anche " + string.Join(", ", freqs.Skip(1)) + ")";
            return text;
        }

        private static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is string s ? s.Trim() : "";

        private static int Int(Dictionary<string, object> d, string k, int fallback) => d.TryGetValue(k, out var v) && v is double n ? (int)n : fallback;

        public static Show ShowFromJson(Dictionary<string, object> d) => new Show
        {
            Name = Str(d, "name"),
            Host = Str(d, "host"),
            Group = Str(d, "group"),
            Station = Str(d, "station"),
            Days = Int(d, "days", Alarm.Weekdays) & Alarm.EveryDay,
            Slots = Str(d, "slots"),
            Image = Str(d, "image").Length > 0 ? Str(d, "image") : null,
            Podcast = Str(d, "podcast"),
            PresetCover = Str(d, "cover").StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Str(d, "cover") : null,
        };

        /// <summary>Nel formato della versione per Mac (impostazione "shows").</summary>
        public static Dictionary<string, object> ShowToJson(Show s)
        {
            var d = new Dictionary<string, object>
            {
                ["name"] = s.Name, ["host"] = s.Host, ["group"] = s.Group, ["station"] = s.Station, ["days"] = s.Days, ["slots"] = s.Slots,
            };
            if (!string.IsNullOrEmpty(s.Image)) d["image"] = s.Image;
            return d;
        }

        public static List<Show> ShowsFromJson(object value) =>
            value is List<object> l
                ? l.OfType<Dictionary<string, object>>().Select(ShowFromJson).Where(s => s.Name.Length > 0 && SlotsFromString(s.Slots) != null).ToList()
                : new List<Show>();

        /// <summary>
        /// palinsesti.json sempre aggiornato (cartella palinsesti/ del repository, ramo main): l'app lo scarica una volta
        /// al giorno, così un palinsesto cambiato arriva senza una nuova versione.
        /// </summary>
        public const string SiteUrl = "https://paselsoft.github.io/radiotray-mac/";   // dashboard dei palinsesti (cartella sito/)
        public const string OnlineUrl = "https://raw.githubusercontent.com/paselsoft/radiotray-mac/main/resources/palinsesti.json";

        /// <summary>
        /// Unisce i palinsesti dell'app con quelli scaricati da GitHub, radio per radio: vale quello scaricato se è
        /// aggiornato almeno quanto quello dell'app (campo "updated"), e restano le radio che l'app ha e GitHub non
        /// ancora (versione di prova più nuova di quella pubblicata). Restituisce il JSON unito.
        /// </summary>
        public static string MergeSchedules(string bundled, string downloaded)
        {
            List<object> Radios(string json, out Dictionary<string, object> root)
            {
                root = null;
                try { root = Json.Parse(json ?? "") as Dictionary<string, object>; }
                catch (Json.JsonException) { }
                return root != null && root.TryGetValue("radios", out var r) && r is List<object> l ? l : new List<object>();
            }
            var mine = Radios(bundled, out var bundledRoot);
            var theirs = Radios(downloaded, out var downloadedRoot);
            if (theirs.Count == 0) return bundled ?? "";
            string NameOf(object o) => o is Dictionary<string, object> d ? Str(d, "name") : "";
            string UpdatedOf(object o) => o is Dictionary<string, object> d ? Str(d, "updated") : "";
            var result = new List<object>();
            foreach (var r in mine)
            {
                var other = theirs.FirstOrDefault(t => NameOf(t) == NameOf(r));
                if (other is Dictionary<string, object> od && r is Dictionary<string, object> rd && string.CompareOrdinal(UpdatedOf(other), UpdatedOf(r)) >= 0)
                {
                    // quello scaricato, con i campi che non ha ancora presi dall'app (per esempio "fm" in una versione di prova)
                    var mergedRadio = new Dictionary<string, object>(od);
                    foreach (var kv in rd) if (!mergedRadio.ContainsKey(kv.Key)) mergedRadio[kv.Key] = kv.Value;
                    result.Add(mergedRadio);
                }
                else result.Add(r);
            }
            foreach (var t in theirs)
                if (!mine.Any(r => NameOf(r) == NameOf(t))) result.Add(t);
            var root = downloadedRoot ?? bundledRoot ?? new Dictionary<string, object>();
            root["radios"] = result;
            return Json.Write(root);
        }

        /// <summary>Il file palinsesti.json; elenco vuoto se non è valido.</summary>
        public static List<Radio> ParseBuiltIn(string json)
        {
            var radios = new List<Radio>();
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return radios; }
            if (root == null || !(root.TryGetValue("radios", out var r) && r is List<object> list)) return radios;
            foreach (var d in list.OfType<Dictionary<string, object>>())
            {
                var radio = new Radio { Name = Str(d, "name"), Source = Str(d, "source"), Updated = Str(d, "updated") };
                if (d.TryGetValue("match", out var m) && m is List<object> ml)
                    radio.Match = ml.OfType<string>().Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length >= 4).ToList();
                radio.Shows = ShowsFromJson(d.TryGetValue("shows", out var s) ? s : null);
                if (d.TryGetValue("fm", out var fm) && fm is Dictionary<string, object> fmd)
                    foreach (var kv in fmd)
                        if (kv.Value is List<object> fl) radio.Fm[kv.Key] = fl.OfType<string>().Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                string publisher = Str(d, "podcasts");
                foreach (var show in radio.Shows)
                {
                    show.BuiltIn = true;
                    show.Publisher = publisher;
                    // foto del programma indicata nel palinsesto (campo "cover"), al posto della copertina del podcast
                    if (show.Cover == null && show.PresetCover != null) show.Cover = show.PresetCover;
                    if (show.Station.Length == 0) show.Station = radio.Name;
                }
                if (radio.Match.Count > 0) radios.Add(radio);
            }
            return radios;
        }

        /// <summary>La radio del palinsesto già pronto a cui appartiene quell'indirizzo, oppure null.</summary>
        public static Radio RadioForUrl(IEnumerable<Radio> radios, string url)
        {
            string u = (url ?? "").ToLowerInvariant();
            // "…$" = l'indirizzo finisce così (per distinguere "rtl-1025" da "rtl-1025-broandsis")
            return u.Length == 0 ? null : radios.FirstOrDefault(r => r.Match.Any(m => m.EndsWith("$") ? u.EndsWith(m.Substring(0, m.Length - 1)) : u.Contains(m)));
        }

        /// <summary>"Lu–Ve 18:30-21:00" per gli elenchi.</summary>
        public static string Describe(Show s) => $"{Alarm.DescribeDays(s.Days)} {s.Slots}";
    }
}
