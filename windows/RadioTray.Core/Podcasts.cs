using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace RadioTray
{
    /// <summary>Una puntata di un podcast: titolo, data, indirizzo dell'audio, foto.</summary>
    public sealed class Episode
    {
        public string Title = "";
        public string Url = "";
        public string Image;
        public DateTime? Date;   // UTC
        public double Duration;  // secondi, 0 se non si sa
        // podcast del sito (PodcastLibrary): id della puntata (lo stesso del sito), pagina, podcast e la sua copertina
        public string Id, Link, Podcast, PodcastImage;
    }

    /// <summary>
    /// "Riprendi da dove eri": a che punto sei arrivato in ogni puntata (indirizzo → secondi), salvato in un file.
    /// Si tengono le ultime 200; una puntata quasi finita si dimentica.
    /// </summary>
    public sealed class EpisodePositions
    {
        private readonly List<KeyValuePair<string, double>> _list = new List<KeyValuePair<string, double>>();
        public const int Limit = 200;

        public static EpisodePositions Parse(string json)
        {
            var p = new EpisodePositions();
            try
            {
                if (Json.Parse(json ?? "") is List<object> list)
                    foreach (var o in list.OfType<Dictionary<string, object>>())
                        if (o.TryGetValue("url", out var u) && u is string url && o.TryGetValue("seconds", out var s) && s is double sec && sec > 0)
                            p._list.Add(new KeyValuePair<string, double>(url, sec));
            }
            catch (Json.JsonException) { }
            return p;
        }

        public string ToJson() => Json.Write(_list.Select(kv => (object)new Dictionary<string, object> { ["url"] = kv.Key, ["seconds"] = Math.Round(kv.Value) }).ToList());

        /// <summary>Da dove riprendere (0 = dall'inizio).</summary>
        public double Get(string url) => _list.FirstOrDefault(kv => kv.Key == url).Value;

        /// <summary>Ricorda il punto; prima dei 30 secondi o negli ultimi 30 (duration se si sa) la puntata si dimentica.</summary>
        public void Set(string url, double seconds, double duration)
        {
            _list.RemoveAll(kv => kv.Key == url);
            if (seconds < 30 || (duration > 0 && seconds > duration - 30)) return;
            _list.Insert(0, new KeyValuePair<string, double>(url, seconds));
            if (_list.Count > Limit) _list.RemoveRange(Limit, _list.Count - Limit);
        }
    }

    /// <summary>
    /// Riascolta l'ultima puntata (come src/RTPodcasts.m della versione Mac): il podcast del programma si trova nel
    /// catalogo di Apple Podcasts (lo stesso nome e lo stesso editore usati per la copertina), le puntate nel suo feed RSS.
    /// </summary>
    public static class Podcasts
    {
        public const int MaxEpisodes = 5;

        /// <summary>Il feed RSS del podcast con lo stesso nome e lo stesso editore, oppure null.</summary>
        public static string FeedUrlFromJson(string json, string name, string publisher)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("results", out var r) && r is List<object> results)) return null;
            string n = Artwork.Normalized(name), p = Artwork.Normalized(publisher);
            if (n.Length == 0 || p.Length == 0) return null;
            foreach (var item in results.OfType<Dictionary<string, object>>())
            {
                string collection = item.TryGetValue("collectionName", out var c) ? c as string : null;
                string artist = item.TryGetValue("artistName", out var a) ? a as string : null;
                if (Artwork.Normalized(collection) != n || Artwork.Normalized(artist) != p) continue;
                string feed = item.TryGetValue("feedUrl", out var f) ? f as string : null;
                if (!string.IsNullOrEmpty(feed) && feed.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return feed;
            }
            return null;
        }

        /// <summary>Le ultime puntate del feed (dalla più recente), solo quelle con un file audio; null se non è un feed RSS.</summary>
        public static List<Episode> EpisodesFromRss(string xml, int max = MaxEpisodes)
        {
            var doc = new XmlDocument { XmlResolver = null };
            try
            {
                using (var reader = XmlReader.Create(new System.IO.StringReader(xml ?? ""),
                                                     new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }))
                    doc.Load(reader);
            }
            catch (XmlException) { return null; }
            if (doc.DocumentElement == null || doc.DocumentElement.LocalName != "rss") return null;
            var list = new List<Episode>();
            foreach (XmlElement item in doc.GetElementsByTagName("item"))
            {
                var e = new Episode();
                foreach (XmlNode node in item.ChildNodes)
                {
                    if (!(node is XmlElement el)) continue;
                    switch (el.LocalName)
                    {
                        case "title":
                            if (el.NamespaceURI.Length == 0) e.Title = OneLine(el.InnerText);
                            break;
                        case "pubDate":
                            e.Date = ParseDate(el.InnerText);
                            break;
                        case "enclosure":
                            string type = el.GetAttribute("type").ToLowerInvariant();
                            string url = el.GetAttribute("url").Trim();
                            if (url.Length > 0 && (type.Length == 0 || type.StartsWith("audio/", StringComparison.Ordinal))) e.Url = url;
                            break;
                        case "image":
                            string href = el.GetAttribute("href").Trim();
                            if (href.StartsWith("http", StringComparison.OrdinalIgnoreCase)) e.Image = href;
                            break;
                        case "duration":
                            e.Duration = ParseDuration(el.InnerText);
                            break;
                    }
                }
                if (e.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) list.Add(e);
            }
            // di solito il feed è già dalla più recente, ma non sempre
            return list.Select((e, i) => (e, i)).OrderByDescending(x => x.e.Date ?? DateTime.MinValue).ThenBy(x => x.i)
                       .Take(max).Select(x => x.e).ToList();
        }

        /// <summary>"01:03:41", "63:41" o "3821" (secondi) → secondi; 0 se non si capisce.</summary>
        public static double ParseDuration(string text)
        {
            var parts = (text ?? "").Trim().Split(':');
            double total = 0;
            foreach (var part in parts)
            {
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || v < 0) return 0;
                total = total * 60 + v;
            }
            return parts.Length > 3 ? 0 : total;
        }

        /// <summary>
        /// Le puntate di un programma da RaiPlay Sound ("/programmi/….json"): titolo, data, audio, foto e durata,
        /// dalla più recente; null se non è la pagina di un programma.
        /// </summary>
        public static List<Episode> EpisodesFromRaiProgramJson(string json, int max = MaxEpisodes)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null) return null;
            var block = root.TryGetValue("block", out var b) ? b as Dictionary<string, object> : null;
            if (block == null || !(block.TryGetValue("cards", out var c) && c is List<object> cards)) return null;
            string S(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? (v as string ?? "").Trim() : "";
            var list = new List<Episode>();
            foreach (var card in cards.OfType<Dictionary<string, object>>())
            {
                var audio = card.TryGetValue("audio", out var a) ? a as Dictionary<string, object> : null;
                string url = S(audio, "url");
                if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                var e = new Episode { Url = url, Title = S(card, "episode_title").Length > 0 ? S(card, "episode_title") : S(card, "title") };
                e.Duration = ParseDuration(S(audio, "duration"));
                if (DateTime.TryParseExact(S(card, "create_date"), "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                    e.Date = DateTime.SpecifyKind(day.AddHours(12), DateTimeKind.Utc);   // a mezzogiorno: il giorno giusto in ogni fuso
                string img = S(card, "image").Length > 0 ? S(card, "image") : S(audio, "poster");
                if (img.StartsWith("/", StringComparison.Ordinal)) img = "https://www.raiplaysound.it" + img;
                if (img.StartsWith("http", StringComparison.OrdinalIgnoreCase)) e.Image = img;
                list.Add(e);
            }
            return list.Select((e, i) => (e, i)).OrderByDescending(x => x.e.Date ?? DateTime.MinValue).ThenBy(x => x.i)
                       .Take(max).Select(x => x.e).ToList();
        }

        /// <summary>Le puntate preparate dal sito dei palinsesti (puntate.json, ogni 3 ore), quando il feed non si legge.</summary>
        public const string SiteEpisodesUrl = "https://paselsoft.github.io/radiotray-mac/puntate.json";

        /// <summary>Da puntate.json del sito: le puntate del programma di quella radio; null se non ci sono.</summary>
        public static List<Episode> EpisodesFromSiteJson(string json, string radio, string show)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            var radios = root != null && root.TryGetValue("radios", out var r) ? r as Dictionary<string, object> : null;
            var shows = radios != null && radios.TryGetValue(radio ?? "", out var s) ? s as Dictionary<string, object> : null;
            if (shows == null || !(shows.TryGetValue(show ?? "", out var l) && l is List<object> list)) return null;
            var output = new List<Episode>();
            foreach (var o in list.OfType<Dictionary<string, object>>())
            {
                string Str(string k) => o.TryGetValue(k, out var v) ? (v as string ?? "").Trim() : "";
                if (!Str("url").StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                var e = new Episode { Title = Str("title"), Url = Str("url"), Image = Str("image").StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Str("image") : null };
                if (DateTime.TryParse(Str("date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d))
                    e.Date = DateTime.SpecifyKind(d, DateTimeKind.Utc);
                output.Add(e);
            }
            return output.Count > 0 ? output : null;
        }

        /// <summary>"1:05:09" o "12:34" per mostrare posizione e durata.</summary>
        public static string Clock(double seconds)
        {
            long s = (long)Math.Max(0, Math.Floor(seconds));
            return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
        }

        private static readonly string[] Months = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

        /// <summary>Data RFC 822 dei feed ("Fri, 04 Dec 2026 20:45:00 GMT", "+0100"…) in UTC; null se non si capisce.</summary>
        public static DateTime? ParseDate(string text)
        {
            var m = Regex.Match(text ?? "", @"(\d{1,2})\s+([A-Za-z]{3})[a-z]*\s+(\d{4})\s+(\d{1,2}):(\d{2})(?::(\d{2}))?\s*(GMT|UTC?|Z|[+-]\d{4}|[A-Z]{3})?");
            if (!m.Success) return null;
            int month = Array.IndexOf(Months, m.Groups[2].Value.ToLowerInvariant()) + 1;
            if (month == 0) return null;
            try
            {
                var d = new DateTime(int.Parse(m.Groups[3].Value), month, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[4].Value),
                                     int.Parse(m.Groups[5].Value), m.Groups[6].Success ? int.Parse(m.Groups[6].Value) : 0, DateTimeKind.Utc);
                string zone = m.Groups[7].Value;
                if (zone.Length == 5 && (zone[0] == '+' || zone[0] == '-'))
                {
                    int minutes = int.Parse(zone.Substring(1, 2)) * 60 + int.Parse(zone.Substring(3, 2));
                    d = d.AddMinutes(zone[0] == '+' ? -minutes : minutes);
                }
                else if (zone == "EST") d = d.AddHours(5);
                else if (zone == "EDT") d = d.AddHours(4);
                else if (zone == "PST") d = d.AddHours(8);
                else if (zone == "PDT") d = d.AddHours(7);
                return d;
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        private static readonly CultureInfo Italian = new CultureInfo("it-IT");

        /// <summary>Voce del menu: "ven 4 dic · La zanzara del 4 dicembre 2026" (data nell'ora locale).</summary>
        public static string Label(Episode e)
        {
            string title = e.Title.Length > 0 ? e.Title : "Puntata";
            if (e.Date == null) return title;
            var local = e.Date.Value.ToLocalTime();
            string day = local.ToString("ddd d MMM", Italian).Replace(".", "");
            return day + " · " + title;
        }

        private static string OneLine(string s) => Regex.Replace(s ?? "", @"\s+", " ").Trim();
    }
}
