using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace RadioTray
{
    /// <summary>
    /// Copertine dal catalogo pubblico di Apple (iTunes Search API: gratuita, senza chiave) e loghi delle stazioni
    /// dall'archivio Radio Browser. Come sul Mac, una copertina si accetta solo se l'artista corrisponde.
    /// </summary>
    public static class Artwork
    {
        /// <summary>Testo semplificato per i confronti: minuscolo, senza accenti, solo lettere e cifre.</summary>
        public static string Normalized(string text)
        {
            var d = (text ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in d)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>Il titolo senza le aggiunte: "Song (Remix)", "Song [Live]", "Song - Edit", "Song feat. X" → "Song".</summary>
        public static string CoreTitle(string title)
        {
            string t = title ?? "";
            foreach (var cut in new[] { " (", " [", " - ", " feat.", " ft." })
            {
                int i = t.IndexOf(cut, StringComparison.OrdinalIgnoreCase);
                if (i > 0) t = t.Substring(0, i);
            }
            return t;
        }

        private static bool Matches(string a, string b)
        {
            string x = Normalized(a), y = Normalized(b);
            if (x.Length == 0 || y.Length == 0) return false;
            return x == y || x.Contains(y) || y.Contains(x);
        }

        // web radio di Radio Monte Carlo ("rmcweb001"…): il loro logo dal sito di RMC, perché l'archivio Radio Browser
        // non conosce gli indirizzi edge.radiomontecarlo.net (la 014, Music Star Mina, ha il logo di RMC)
        private static readonly Dictionary<string, string> RmcWebLogos = new Dictionary<string, string>
        {
            ["001"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfSElUU19XZWJSYWRpby0xNjAxNTI4MjA4MzE4LTMuanBnLXJtY19oaXRzLTMuanBn/-/0/0?r=e03719966665665d902cd409e6162b62",
            ["002"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQnVkZGhhLUJhcl9NQ19XZWJSYWRpby0xNjYzNTc2NjI5NDI2LTIuanBnLXJtY19idWRkaGFfYmFyX21vbnRlX2NhcmxvX19fcmFkaW8tMi5qcGc/-/0/0?r=69c342c93c72a467bc4a4d4d21dc45a5",
            ["003"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUkJfV2ViUmFkaW8tMTYwMTUyODc4MjI5Ni0yLmpwZy1yYWRpb19tb250ZV9jYXJsb19yX2ItMi5qcGc/-/0/0?r=e23f3b85bd59e30b94b5f03ea46eee30",
            ["004"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQ09PTF9XZWJSYWRpby0xNjAxNTI3OTYzMDE1LTIuanBnLXJtY19jb29sLTIuanBn/-/0/0?r=d19f9da37b774c754b093306a3286f49",
            ["005"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfSVRBTElBX1dlYlJhZGlvLTE2MDE1MjgzMTIyNDktMi5qcGctcm1jX2l0YWxpYS0yLmpwZw/-/0/0?r=469f231ef9b39dceec5c7a35416bf7db",
            ["006"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTE9WRVNPTkdfV2ViUmFkaW8tMTYwMTUyODM3MjA5MS0yLmpwZy1ybWNfbG92ZV9zb25ncy0yLmpwZw/-/0/0?r=9be45394807c9a67d7dbeeac76938cf8",
            ["007"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfR1JFQVRTX1dlYlJhZGlvLTE2MDE1MjgxNDU2OTAtMi5qcGctcm1jX2dyZWF0X2FydGlzdHMtMi5qcGc/-/0/0?r=f1b88deae26714235095a3eab161dd04",
            ["008"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfODBfV2ViUmFkaW8tMTYwMTUyNzczNjc2My0yLmpwZy1ybWNfODAtMi5qcGc/-/0/0?r=9aea69577e5f16f5c2f315fa43f89832",
            ["009"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfOTBfV2ViUmFkaW8tMTYwMTUyNzgwNDM5My0yLmpwZy1ybWNfOTAtMi5qcGc/-/0/0?r=f0b7e3e3fbb974ecf8efc50d592191f8",
            ["010"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTUFSSU5FX1dlYlJhZGlvLTE2MDE1Mjg0NDM3MDktMi5qcGctcm1jX21hcmluZS0yLmpwZw/-/0/0?r=2005faa852aaaf29d177d9a608ad28a4",
            ["011"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTkVXQ0xBU1NJQ19XZWJSYWRpby0xNjAxNTI4NjE0MDk4LTIuanBnLXJtY19uZXdfY2xhc3NpY3MtMi5qcGc/-/0/0?r=266543f853714796d3a116265433a94f",
            ["012"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfTUNTdG9yeV9XZWJSYWRpby0xNjAxNTI4NTMzMzk3LTIuanBnLW1vbnRlX2NhcmxvX25pZ2h0c19zdG9yeS0yLmpwZw/-/0/0?r=74847a5d03b0d5ae4ab5a1b8514ba7fb",
            ["014"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8wNS9jcm9wcGVkLWZhdmljb25fMS0xLnBuZw/-/0/0?r=073a79d0fa661589553336655a8ac844",
            ["015"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUk9NQU5USUNfUk9DS19XZWJSYWRpby0xNjAxNTI4ODU5NTY5LTIuanBnLXJvbWFudGljX3JvY2stMi5qcGc/-/0/0?r=176c4f962c5d461cf6e8da30c2780ab3",
            ["016"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQUNPVVNUSUNfV2ViUmFkaW8tMTYwMTUyOTMxODkwNy0yLmpwZy1yYWRpb19tb250ZV9jYXJsb19hY291c3RpYy0yLmpwZw/-/0/0?r=7c8c561b274f7cf9b0e567ee3f5e655b",
            ["017"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfQkxVRU1PT05fV2ViUmFkaW8tMTY2Njg1NjkzMTkyMi0zLmpwZy1ibHVlbW9vbi0zLmpwZw/-/0/0?r=c65d9167ecb6ef31c78faa5842b03b12",
            ["018"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUEFSVFlfV2ViUmFkaW8tMTYwMTUyODY5MTI1NS0yLmpwZy1ybWNfcGFydHktMi5qcGc/-/0/0?r=43e3ce305664a9cb9110e7898ed8f996",
            ["019"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfSkFaWl9XZWJSYWRpby0xNjQxMjkxMTg2MjIzLTIuanBnLXJhZGlvX21vbnRlX2NhcmxvX2phenotMi5qcGc/-/0/0?r=0734ac952c658baffc80b6d66b3c7a46",
            ["020"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfVklQTG91bmdlX1dlYlJhZGlvLTE2MDE1Mjg5ODMxNDUtMi5qcGctcm1jX3ZpcF9sb3VuZ2UtMi5qcGc/-/0/0?r=82da301ef23346551bbc47a6b87360c0",
            ["021"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUlVOTklOR19XZWJSYWRpby0xNjAxNTI4OTE4Mzc3LTIuanBnLXJ1bm5pbmdfcmFkaW8tMi5qcGc/-/0/0?r=8b6e38f6090c5230243cf633925b02a7",
            ["022"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfVk9ZQUdFX1dlYlJhZGlvLTE2MDE1MjkwMzU4ODktMi5qcGctcmFkaW9fbW9udGVfY2FybG9fdm95YWdlX3ZveWFnZS0yLmpwZw/-/0/0?r=2eec13da498095d056ab92a8b9d39e19",
            ["023"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfRklUTkVTU19XZWJSYWRpby0xNjAxNTI4MDg3MTQzLTIuanBnLWd5bV9yYWRpby0yLmpwZw/-/0/0?r=1d44cc9a71f5846bc86c0660ce00df94",
            ["025"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfRElTQ09GVU5LX1dlYlJhZGlvLTE2MDE1MjgwMjc0NTAtMi5qcGctcmFkaW9fbW9udGVfY2FybG9fZGlzY29fZnVuay0yLmpwZw/-/0/0?r=06eb2ddffdb97e7152e23ab50f34765f",
            ["026"] = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cucmFkaW9tb250ZWNhcmxvLm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8xMC9STUNfUExBTkVUX1dlYlJhZGlvX3NwZWNpYWwtMTY1MDQ0NzIyMzA4Mi0yLmpwZy1wbGFuZXQtMi5qcGc/-/0/0?r=9e150cdc4f8f972a0aa3ea1d63eb0afe",
        };

        // radio Rai (canale riconosciuto dall'indirizzo, come per il programma in onda): logo di RaiPlay Sound
        private static readonly Dictionary<string, string> RaiLogos = new Dictionary<string, string>
        {
            ["rai-radio-1"] = "https://www.raiplaysound.it/dl/img/2023/04/19/1681890954745_logo-radio-1-2048x2048.png",
            ["rai-radio-2"] = "https://www.raiplaysound.it/dl/img/2021/12/09/1639047094089_radio-2_600x6001.png",
            ["rai-radio-3"] = "https://www.raiplaysound.it/dl/img/2021/12/09/1639049150856_Radio%203_Logo%20RGB.png",
            ["rai-isoradio"] = "https://www.raiplaysound.it/dl/img/2021/12/09/1639049177629_radio-isoradio_600x6001.png",
        };

        private const string Radio105Logo = "https://img-api.cloud.mediaset.net/api/images/rd/v1/ita/aHR0cHM6Ly93d3cuMTA1Lm5ldC93cC1jb250ZW50L3VwbG9hZHMvMjAyNS8wMy9sb2dvX2NvbG9yZWQucG5n/-/0/0?r=7a2735470f07c50e2cbe26fd2470a4e8";

        /// <summary>Logo già noto per questo stream (web radio di RMC, Radio 105, Rai Radio 1/2/3 e Isoradio), oppure null.</summary>
        public static string KnownLogo(string streamUrl)
        {
            string lower = (streamUrl ?? "").ToLowerInvariant();
            if (lower.Contains("unitedradio.it/radio105.") || lower.Contains("unitedradio.it/105")) return Radio105Logo;   // Radio 105 e le sue web radio
            string rai = OnAir.RaiChannel(streamUrl);
            if (rai != null && RaiLogos.TryGetValue(rai, out var raiLogo)) return raiLogo;
            var m = System.Text.RegularExpressions.Regex.Match((streamUrl ?? "").ToLowerInvariant(), @"(unitedradio\.it|radiomontecarlo\.net)/rmcweb(\d{3})\b");
            return m.Success && RmcWebLogos.TryGetValue(m.Groups[2].Value, out var logo) ? logo : null;
        }

        public static string SearchUrl(string title, string artist) =>
            "https://itunes.apple.com/search?term=" + Uri.EscapeDataString($"{artist} {CoreTitle(title)}") +
            "&media=music&entity=song&limit=10&country=it";   // negozio italiano: ha anche i brani italiani (Coez…), non solo quelli internazionali

        /// <summary>Chiave della cache: artista e titolo semplificati.</summary>
        public static string CacheKey(string title, string artist) => Normalized(artist) + "|" + Normalized(CoreTitle(title));

        /// <summary>Indirizzo della copertina (600×600) scelto tra i risultati, oppure null.</summary>
        public static string ArtworkUrlFromJson(string json, string title, string artist)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("results", out var r) && r is List<object> results)) return null;
            string firstArtist = (artist ?? "").Split('&', ',', '/', ';')[0];
            string best = null;
            int bestScore = 0;
            foreach (var item in results.OfType<Dictionary<string, object>>())
            {
                string art = item.TryGetValue("artworkUrl100", out var a) ? a as string : null;
                string rArtist = item.TryGetValue("artistName", out var ra) ? ra as string : null;
                string rTrack = item.TryGetValue("trackName", out var rt) ? rt as string : null;
                if (art == null || rArtist == null) continue;
                // l'artista deve corrispondere (anche solo in parte: "Mina" e "Mina & Celentano")
                if (!Matches(rArtist, artist) && !Matches(rArtist, firstArtist)) continue;
                int score = rTrack != null && Matches(CoreTitle(rTrack), CoreTitle(title)) ? 2 : 1;
                if (score > bestScore) { bestScore = score; best = art; }
            }
            return best?.Replace("100x100", "600x600");
        }

        /// <summary>
        /// Il podcast da cercare per la copertina di un programma del palinsesto già pronto: il campo "podcast", altrimenti
        /// il nome senza le aggiunte tra parentesi ("Melog (replica)" → "Melog"); null se non c'è ("-") o manca l'editore.
        /// </summary>
        public static string PodcastName(Show show)
        {
            if (show == null || !show.BuiltIn || string.IsNullOrWhiteSpace(show.Publisher)) return null;
            string name = (show.Podcast ?? "").Trim();
            if (name == "-") return null;
            if (name.Length == 0)
            {
                name = show.Name.Trim();
                int i = name.LastIndexOf(" (", StringComparison.Ordinal);
                if (i > 0 && name.EndsWith(")", StringComparison.Ordinal)) name = name.Substring(0, i).Trim();
            }
            return Normalized(name).Length > 0 ? name : null;
        }

        public static string PodcastSearchUrl(string name) =>
            "https://itunes.apple.com/search?term=" + Uri.EscapeDataString(name ?? "") + "&media=podcast&entity=podcast&country=it&limit=15";

        public static string PodcastCacheKey(string name, string publisher) => "podcast|" + Normalized(publisher) + "|" + Normalized(name);

        /// <summary>
        /// Copertina (600×600) del podcast con lo stesso nome (a parte maiuscole, accenti e punteggiatura) e dello stesso
        /// editore, oppure null: niente somiglianze, per non mostrare la copertina di un altro programma.
        /// </summary>
        public static string PodcastArtworkFromJson(string json, string name, string publisher)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("results", out var r) && r is List<object> results)) return null;
            string n = Normalized(name), p = Normalized(publisher);
            if (n.Length == 0 || p.Length == 0) return null;
            foreach (var item in results.OfType<Dictionary<string, object>>())
            {
                string collection = item.TryGetValue("collectionName", out var c) ? c as string : null;
                string artist = item.TryGetValue("artistName", out var a) ? a as string : null;
                if (Normalized(collection) != n || Normalized(artist) != p) continue;
                if (item.TryGetValue("artworkUrl600", out var big) && big is string b && b.Length > 0) return b;
                if (item.TryGetValue("artworkUrl100", out var small) && small is string s && s.Length > 0) return s.Replace("100x100", "600x600");
            }
            return null;
        }

        public static string LogoByUrlQuery(string server, string stationUrl) =>
            $"https://{server}/json/stations/byurl?url=" + Uri.EscapeDataString(stationUrl ?? "");

        public static string LogoByNameQuery(string server, string name) =>
            $"https://{server}/json/stations/search?name=" + Uri.EscapeDataString(name ?? "") + "&order=clickcount&reverse=true&limit=10";

        /// <summary>Il sito della radio dai risultati di Radio Browser, senza "www." ("smoothjazz.com"), oppure null.</summary>
        public static string HomepageHostFromJson(string json)
        {
            List<object> list;
            try { list = Json.Parse(json) as List<object>; }
            catch (Json.JsonException) { return null; }
            if (list == null) return null;
            foreach (var s in list.OfType<Dictionary<string, object>>())
            {
                string h = (s.TryGetValue("homepage", out var v) ? v as string : null)?.Trim() ?? "";
                if (!Uri.TryCreate(h, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) continue;
                string host = u.Host.ToLowerInvariant();
                if (host.StartsWith("www.", StringComparison.Ordinal)) host = host.Substring(4);
                if (host.Length > 3 && host.Contains(".")) return host;
            }
            return null;
        }

        /// <summary>Indirizzo della ricerca di TuneIn.</summary>
        public static string TuneInSearchUrl(string query) =>
            "https://opml.radiotime.com/Search.ashx?query=" + Uri.EscapeDataString(query ?? "") + "&render=json";

        // solo lettere e cifre, minuscole e senza accenti: "SmoothJazz.com Global" → "smoothjazzcomglobal"
        private static string Compact(string text)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in (text ?? "").Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant())
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) sb.Append(c);
            return sb.ToString();
        }

        /// <summary>
        /// Il logo grande (600×600) della stazione tra i risultati di TuneIn: una stazione il cui nome contiene tutte le
        /// parole del nome della radio, altrimenti una con il sito nel nome ("SmoothJazz.com"); null se nessuna corrisponde.
        /// </summary>
        public static string TuneInLogoFromJson(string json, string name, string host)
        {
            Dictionary<string, object> root;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (root == null || !(root.TryGetValue("body", out var b) && b is List<object> body)) return null;
            var words = System.Text.RegularExpressions.Regex.Split(name ?? "", @"[^\p{L}\p{N}]+").Select(Compact).Where(w => w.Length >= 2).ToList();
            string site = string.IsNullOrEmpty(host) ? "" : Compact(host);   // "smoothjazz.com" → "smoothjazzcom"
            // prima una stazione con tutte le parole del nome, poi una con il sito nel nome
            foreach (bool bySiteOnly in new[] { false, true })
            foreach (var item in body.OfType<Dictionary<string, object>>())
            {
                if (!(item.TryGetValue("item", out var kind) && kind as string == "station")) continue;
                string image = item.TryGetValue("image", out var im) ? im as string ?? "" : "";
                if (!image.Contains("tunein.com/")) continue;
                string text = Compact(item.TryGetValue("text", out var t) ? t as string : "");
                bool ok = bySiteOnly ? site.Length >= 6 && text.Contains(site) : words.Count > 0 && words.All(text.Contains);
                if (!ok) continue;
                string big = image.Split('?')[0].Replace("/images/logoq.", "/images/logog.");   // 145×145 → 600×600
                return big.StartsWith("http://", StringComparison.Ordinal) ? "https://" + big.Substring(7) : big;
            }
            return null;
        }

        /// <summary>I loghi utilizzabili tra i risultati di Radio Browser (niente SVG né pagine di Facebook).</summary>
        public static List<string> FaviconsFromJson(string json)
        {
            var output = new List<string>();
            List<object> list;
            try { list = Json.Parse(json) as List<object>; }
            catch (Json.JsonException) { return output; }
            if (list == null) return output;
            foreach (var s in list.OfType<Dictionary<string, object>>())
            {
                string f = (s.TryGetValue("favicon", out var v) ? v as string : null)?.Trim() ?? "";
                string lower = f.ToLowerInvariant();
                if (!lower.StartsWith("http://", StringComparison.Ordinal) && !lower.StartsWith("https://", StringComparison.Ordinal)) continue;
                if (lower.Contains(".svg") || lower.Contains("facebook.com")) continue;
                if (!output.Contains(f)) output.Add(f);
            }
            return output;
        }
    }

    /// <summary>Radiosveglia: ora, giorni della settimana (lunedì = bit 0 … domenica = bit 6), come sul Mac.</summary>
    public static class Alarm
    {
        public const int Weekdays = 0x1F;
        public const int EveryDay = 0x7F;
        /// <summary>Minuti di tolleranza: un PC che si risveglia poco dopo l'ora fa suonare lo stesso.</summary>
        public const int GraceMinutes = 10;

        public static int DayBit(DateTime local) => 1 << (((int)local.DayOfWeek + 6) % 7);

        /// <summary>
        /// Deve suonare adesso? Oggi è un giorno scelto, sono passati da 0 a 10 minuti dall'ora
        /// (minuti dalla mezzanotte) e non ha già suonato oggi.
        /// </summary>
        public static bool ShouldFire(DateTime nowLocal, int minutes, int days, DateTime? lastFiredLocal)
        {
            if ((days & DayBit(nowLocal)) == 0) return false;
            if (lastFiredLocal.HasValue && lastFiredLocal.Value.Date == nowLocal.Date) return false;
            int late = nowLocal.Hour * 60 + nowLocal.Minute - minutes;
            return late >= 0 && late <= GraceMinutes;
        }

        /// <summary>Prossima volta in cui suonerà, oppure null se nessun giorno è scelto.</summary>
        public static DateTime? NextFire(DateTime nowLocal, int minutes, int days)
        {
            if ((days & EveryDay) == 0) return null;
            for (int offset = 0; offset <= 7; offset++)
            {
                var day = nowLocal.Date.AddDays(offset);
                if ((days & DayBit(day)) == 0) continue;
                var fire = day.AddMinutes(minutes);
                if (fire > nowLocal) return fire;
            }
            return null;
        }

        /// <summary>"Lu–Ve", "Tutti i giorni", "Sa, Do", "Lu, Me, Ve"…</summary>
        public static string DescribeDays(int days)
        {
            days &= EveryDay;
            if (days == EveryDay) return "Tutti i giorni";
            if (days == Weekdays) return "Lu–Ve";
            if (days == 0x60) return "Sa, Do";
            if (days == 0) return "Nessun giorno";
            var names = new[] { "Lu", "Ma", "Me", "Gi", "Ve", "Sa", "Do" };
            return string.Join(", ", Enumerable.Range(0, 7).Where(i => (days & (1 << i)) != 0).Select(i => names[i]));
        }

        public static string DescribeMinutes(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";
    }
}
