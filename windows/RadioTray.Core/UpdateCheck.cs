using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace RadioTray
{
    /// <summary>
    /// Avviso di nuova versione: legge l'ultima release pubblicata su GitHub (la stessa del Mac, che contiene anche
    /// lo .zip per Windows) e la confronta con la versione in uso.
    /// </summary>
    public static class UpdateCheck
    {
        public const string LatestReleaseUrl = "https://api.github.com/repos/paselsoft/radiotray-mac/releases/latest";

        public sealed class Release
        {
            public string Tag;           // "v1.19.0"
            public string PageUrl;       // pagina della release
            public string WindowsVersion;   // "0.5.0", dal nome dello .zip
            public string DownloadUrl;   // lo .zip per Windows
        }

        /// <summary>La release dal JSON di GitHub; null se non è valida o non contiene lo .zip per Windows.</summary>
        public static Release Parse(string json)
        {
            Dictionary<string, object> d;
            try { d = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (d == null) return null;
            string Str(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) ? v as string : null;
            if (d.TryGetValue("draft", out var draft) && draft is bool db && db) return null;
            if (d.TryGetValue("prerelease", out var pre) && pre is bool pb && pb) return null;
            if (!(d.TryGetValue("assets", out var a) && a is List<object> assets)) return null;
            var re = new Regex(@"^RadioTray-Windows-(\d+(?:\.\d+)*)\.zip$", RegexOptions.IgnoreCase);
            foreach (var asset in assets.OfType<Dictionary<string, object>>())
            {
                var m = re.Match(Str(asset, "name") ?? "");
                string url = Str(asset, "browser_download_url");
                if (!m.Success || url == null || !url.StartsWith("https://", StringComparison.Ordinal)) continue;
                return new Release { Tag = Str(d, "tag_name"), PageUrl = Str(d, "html_url"), WindowsVersion = m.Groups[1].Value, DownloadUrl = url };
            }
            return null;
        }

        /// <summary>Vero se <paramref name="candidate"/> è più nuova di <paramref name="current"/> ("0.10.0" &gt; "0.9.2").</summary>
        public static bool IsNewer(string candidate, string current)
        {
            int[] P(string v) => (v ?? "").Trim().TrimStart('v', 'V').Split('+', '-')[0].Split('.')
                .Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0).ToArray();
            var a = P(candidate);
            var b = P(current);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        /// <summary>Controllo automatico al massimo una volta al giorno.</summary>
        public static bool IsDue(DateTime? lastCheckUtc, DateTime nowUtc) =>
            !lastCheckUtc.HasValue || nowUtc - lastCheckUtc.Value >= TimeSpan.FromHours(24) || lastCheckUtc.Value > nowUtc;
    }
}
