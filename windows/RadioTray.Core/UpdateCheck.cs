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
            public string WindowsVersion;   // "0.5.0", dal nome del file (.zip per Windows, pacchetto per Linux)
            public string FileName;
            public string DownloadUrl;   // lo .zip per Windows
            public long Size;            // dimensione dello .zip (byte), 0 se non si sa
            public string Sha256;        // impronta dello .zip in esadecimale minuscolo, null se GitHub non la dà
        }

        /// <summary>"sha256:95155a…" → "95155a…" (64 cifre esadecimali, minuscole); null se non è un'impronta SHA-256.</summary>
        public static string ParseDigest(string digest)
        {
            string d = (digest ?? "").Trim();
            if (!d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
            d = d.Substring(7).ToLowerInvariant();
            return d.Length == 64 && d.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')) ? d : null;
        }

        /// <summary>
        /// Dove va un file dello .zip nella cartella del programma: "RadioTray/NAudio.Core.dll" → "NAudio.Core.dll"
        /// (la prima cartella si toglie). Null per le cartelle e per i nomi pericolosi ("..", percorsi assoluti).
        /// </summary>
        public static string PackagePath(string entryName)
        {
            string n = (entryName ?? "").Replace('\\', '/');
            if (n.Length == 0 || n.EndsWith("/", StringComparison.Ordinal) || n.StartsWith("/", StringComparison.Ordinal) || n.Contains(":")) return null;
            var parts = n.Split('/').ToList();
            if (parts.Count > 1 && string.Equals(parts[0], "RadioTray", StringComparison.OrdinalIgnoreCase)) parts.RemoveAt(0);
            if (parts.Count == 0 || parts.Any(x => x.Length == 0 || x == "." || x == "..")) return null;
            return string.Join("/", parts);
        }

        /// <summary>Impronta SHA-256 in esadecimale minuscolo.</summary>
        public static string Sha256Hex(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
        }

        /// <summary>
        /// Il file scaricato è quello pubblicato? Dimensione e impronta devono coincidere (se GitHub le dà); senza
        /// impronta non si installa (si apre la pagina, come prima).
        /// </summary>
        public static string Verify(byte[] data, Release release)
        {
            if (data == null || data.Length == 0) return "il file scaricato è vuoto";
            if (release.Size > 0 && data.Length != release.Size) return $"dimensione diversa ({data.Length} byte invece di {release.Size})";
            if (release.Sha256 == null) return "GitHub non indica l'impronta del file";
            return Sha256Hex(data) == release.Sha256 ? null : "l'impronta del file non corrisponde";
        }

        /// <summary>La release dal JSON di GitHub; null se non è valida o non contiene lo .zip per Windows.</summary>
        public static Release Parse(string json) => Parse(json, @"^RadioTray-Windows-(\d+(?:\.\d+)*)\.zip$");

        /// <summary>La stessa cosa per l'app per Linux: il pacchetto "pkg.tar.zst" o "deb".</summary>
        public static Release ParseLinux(string json, string extension) => Parse(json, @"^RadioTray-Linux-(\d+(?:\.\d+)*)\." + Regex.Escape(extension) + "$");

        private static Release Parse(string json, string pattern)
        {
            Dictionary<string, object> d;
            try { d = Json.Parse(json) as Dictionary<string, object>; }
            catch (Json.JsonException) { return null; }
            if (d == null) return null;
            string Str(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) ? v as string : null;
            if (d.TryGetValue("draft", out var draft) && draft is bool db && db) return null;
            if (d.TryGetValue("prerelease", out var pre) && pre is bool pb && pb) return null;
            if (!(d.TryGetValue("assets", out var a) && a is List<object> assets)) return null;
            var re = new Regex(pattern, RegexOptions.IgnoreCase);
            foreach (var asset in assets.OfType<Dictionary<string, object>>())
            {
                var m = re.Match(Str(asset, "name") ?? "");
                string url = Str(asset, "browser_download_url");
                if (!m.Success || url == null || !url.StartsWith("https://", StringComparison.Ordinal)) continue;
                long size = asset.TryGetValue("size", out var sz) && sz is double dsz ? (long)dsz : 0;
                return new Release
                {
                    Tag = Str(d, "tag_name"), PageUrl = Str(d, "html_url"), WindowsVersion = m.Groups[1].Value, FileName = m.Value, DownloadUrl = url,
                    Size = size, Sha256 = ParseDigest(Str(asset, "digest")),
                };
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
