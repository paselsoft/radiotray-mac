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
                    }
                }
                if (e.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) list.Add(e);
            }
            // di solito il feed è già dalla più recente, ma non sempre
            return list.Select((e, i) => (e, i)).OrderByDescending(x => x.e.Date ?? DateTime.MinValue).ThenBy(x => x.i)
                       .Take(max).Select(x => x.e).ToList();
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
