using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    /// <summary>Le ricerche negli archivi di stazioni: Radio Browser, SomaFM, Xiph.</summary>
    internal static class StationSearch
    {
        private static List<FoundStation> _somaFm, _xiph;
        private static DateTime _xiphLoaded;

        private static async Task<string> Download(string url, int seconds, CancellationToken ct)
        {
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timer.CancelAfter(TimeSpan.FromSeconds(seconds));
                using (var r = await Net.GetHeadersAsync(new Uri(url), false, TimeSpan.FromSeconds(15), timer.Token).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) throw new NetException($"HTTP {(int)r.StatusCode}");
                    try { return await r.Content.ReadAsStringAsync(timer.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new NetException("scaricamento troppo lento"); }
                    catch (HttpRequestException e) { throw new NetException(Net.Describe(e, false)); }
                }
            }
        }

        /// <summary>Radio Browser: un server, poi gli altri se non risponde; null se nessuno risponde. Con sigle e nomi corti si riprova con il nome intero.</summary>
        public static async Task<(List<FoundStation> found, string note)> RadioBrowserAsync(RadioBrowser.Mode mode, string text, string country, CancellationToken ct)
        {
            async Task<List<FoundStation>> Query(string words)
            {
                foreach (string server in RadioBrowser.Servers)
                {
                    try
                    {
                        var list = RadioBrowser.StationsFromJson(await Download(RadioBrowser.SearchUrl(server, mode, words, country), 20, ct).ConfigureAwait(false));
                        if (list != null) return list;
                    }
                    catch (NetException e) { Log.Write($"Radio Browser {server} non disponibile: {e.Message}"); }
                }
                return null;
            }
            var found = await Query(text).ConfigureAwait(false);
            if (found != null && found.Count == 0 && mode == RadioBrowser.Mode.Name)
                foreach (string other in RadioBrowser.AlternativeNames(text))
                {
                    found = await Query(other).ConfigureAwait(false);
                    if (found == null || found.Count > 0) return (found, $" (cercato come \"{other}\")");
                }
            return (found, "");
        }

        public static async Task<(List<FoundStation> found, string note)> SomaFmAsync(string text, bool byGenre, CancellationToken ct)
        {
            _somaFm ??= StationDirectories.SomaFmFromJson(await Download(StationDirectories.SomaFmUrl, 30, ct).ConfigureAwait(false));
            return (_somaFm == null ? null : StationDirectories.Search(_somaFm, text, byGenre), "");
        }

        /// <summary>Xiph: l'elenco intero (circa 9 MB) si scarica al massimo una volta al giorno.</summary>
        public static async Task<(List<FoundStation> found, string note)> XiphAsync(string text, bool byGenre, CancellationToken ct)
        {
            if (_xiph == null || DateTime.Now - _xiphLoaded > StationDirectories.XiphMaxAge)
            {
                string path = Path.Combine(AppPaths.Folder, "xiph-stazioni.xml");
                var info = new FileInfo(path);
                if (!info.Exists || DateTime.Now - info.LastWriteTime > StationDirectories.XiphMaxAge)
                {
                    try
                    {
                        string xml = await Download(StationDirectories.XiphUrl, 180, ct).ConfigureAwait(false);
                        if (StationDirectories.XiphFromXml(xml)?.Count > 0) Ui.WriteText(path, xml);
                        else throw new NetException("l'elenco di Xiph adesso non è leggibile, riprova più tardi");
                    }
                    catch (NetException e) when (info.Exists) { Log.Write("Elenco di Xiph non scaricato, uso quello di prima: " + e.Message); }
                }
                _xiph = StationDirectories.XiphFromXml(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false));
                _xiphLoaded = DateTime.Now;
            }
            if (_xiph == null) return (null, "");
            var found = StationDirectories.Search(_xiph, text, byGenre, StationDirectories.XiphMaxResults);
            return (found, found.Count == StationDirectories.XiphMaxResults ? $" (le prime {found.Count}: scrivi qualcosa di più preciso)" : "");
        }
    }
}
