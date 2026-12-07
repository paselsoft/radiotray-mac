using System;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    /// <summary>
    /// Legge a intervalli il servizio "in onda" delle radio che non mandano i titoli nello stream, attraverso il proxy
    /// come il resto: Deejay, Capital e m2o e Radio Italia ogni 20 secondi (brano), le radio Rai ogni 2 minuti
    /// (programma, dal palinsesto del giorno). Gli eventi arrivano sul thread dell'interfaccia.
    /// </summary>
    internal sealed class OnAirPoller : IDisposable
    {
        private enum Kind { Gedi, RadioItalia, Rai, RtlHls }

        private readonly SynchronizationContext _ui;
        private CancellationTokenSource _cts;

        /// <summary>Artista vuoto = nome del programma.</summary>
        public event Action<string, string, string> Song;   // titolo, artista, copertina
        /// <summary>Programma in onda (Rai, Radio Italia senza brano) e la sua immagine; null se non si sa.</summary>
        public event Action<string, string> Program;
        /// <summary>Programma successivo (Rai) e la sua ora di inizio, in ora locale; null se non si sa.</summary>
        public event Action<string, DateTime> NextProgram;
        /// <summary>Rai: la pagina di RaiPlay Sound del programma in onda ("/programmi/….json"), per Riascolta; null se non si sa.</summary>
        public event Action<string> ProgramPath;

        public OnAirPoller(SynchronizationContext ui) { _ui = ui; }

        /// <summary>Parte se la stazione ha un servizio "in onda"; vero se è partito.</summary>
        public bool StartFor(string streamUrl)
        {
            Stop();
            Kind kind;
            string arg;
            if ((arg = OnAir.ServiceUrl(streamUrl)) != null) kind = Kind.Gedi;
            else if (OnAir.IsRadioItalia(streamUrl)) { kind = Kind.RadioItalia; arg = OnAir.RadioItaliaUrl; }
            else if ((arg = OnAir.RaiChannel(streamUrl)) != null) kind = Kind.Rai;
            else if ((arg = OnAir.RtlHlsUrl(streamUrl)) != null) kind = Kind.RtlHls;
            else return false;
            var cts = new CancellationTokenSource();
            _cts = cts;
            Log.Write(kind == Kind.Rai ? "Programma dal palinsesto di RaiPlay Sound: " + arg : "Titoli dal servizio " + new Uri(arg).Host);
            Task.Run(() => Loop(kind, arg, cts.Token));
            return true;
        }

        public void Stop()
        {
            _cts?.Cancel();
            _cts = null;
        }

        private async Task Loop(Kind kind, string arg, CancellationToken ct)
        {
            var interval = TimeSpan.FromSeconds(kind == Kind.Rai ? 120 : 20);
            string last = null;
            int errors = 0;
            while (!ct.IsCancellationRequested)
            {
                if (kind == Kind.RtlHls)
                {
                    try
                    {
                        var found = await RtlSongAsync(arg, ct).ConfigureAwait(false);
                        errors = 0;
                        if (found != null)
                        {
                            var (song, cover) = found.Value;
                            string key = song.title + "\n" + song.artist + "\n" + cover;
                            if (key != last && !ct.IsCancellationRequested)
                            {
                                last = key;
                                if (song.artist.Length == 0)   // parlato o pubblicità: torna il programma del palinsesto
                                    _ui.Post(_ => { if (!ct.IsCancellationRequested) Program?.Invoke(song.title, null); }, null);
                                else
                                    _ui.Post(_ => { if (!ct.IsCancellationRequested) Song?.Invoke(song.title, song.artist, cover); }, null);
                            }
                        }
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception e)
                    {
                        if (++errors == 3) Log.Write("Titoli di RTL non raggiungibili: " + e.Message);
                    }
                    try { await Task.Delay(interval, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                    continue;
                }
                try
                {
                    string url = kind == Kind.Rai ? OnAir.RaiScheduleUrl(arg, DateTime.UtcNow) : arg;
                    using (var r = await Net.GetHeadersAsync(new Uri(url), false, TimeSpan.FromSeconds(15), ct).ConfigureAwait(false))
                    {
                        if (r.IsSuccessStatusCode)
                        {
                            string json = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                            errors = 0;
                            if (kind == Kind.Rai)
                            {
                                string program = OnAir.ProgramInfoFromRaiJson(json, DateTime.UtcNow, out string pcover, out string next, out DateTime nextUtc);
                                string path = OnAir.RaiProgramPathFromJson(json, DateTime.UtcNow);
                                DateTime nextLocal = next == null ? default : nextUtc.ToLocalTime();
                                string pkey = program + "\n" + pcover + "\n" + next + "\n" + nextLocal.Ticks + "\n" + path;
                                if (pkey != last && !ct.IsCancellationRequested)
                                {
                                    last = pkey;
                                    _ui.Post(_ =>
                                    {
                                        if (ct.IsCancellationRequested) return;
                                        NextProgram?.Invoke(next, nextLocal);
                                        ProgramPath?.Invoke(path);
                                        Program?.Invoke(program, pcover);
                                    }, null);
                                }
                            }
                            else
                            {
                                string cover = null;
                                var song = kind == Kind.Gedi ? OnAir.SongFromGediJson(json, out cover) : OnAir.SongFromRadioItaliaJson(json, out cover);
                                string key = song == null ? null : song.Value.title + "\n" + song.Value.artist + "\n" + cover;
                                if (song != null && key != last && !ct.IsCancellationRequested)
                                {
                                    last = key;
                                    var s = song.Value;
                                    if (kind == Kind.RadioItalia && s.artist.Length == 0)   // niente brano: il programma, con la sua immagine
                                        _ui.Post(_ => { if (!ct.IsCancellationRequested) Program?.Invoke(s.title, cover); }, null);
                                    else
                                        _ui.Post(_ => { if (!ct.IsCancellationRequested) Song?.Invoke(s.title, s.artist, cover); }, null);
                                }
                            }
                        }
                        else if (++errors == 3) Log.Write($"Servizio dei titoli: HTTP {(int)r.StatusCode}");
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (Exception e)
                {
                    if (++errors == 3) Log.Write("Servizio dei titoli non raggiungibile: " + e.Message);
                }
                try { await Task.Delay(interval, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }

        /// <summary>Il brano dall'ultimo segmento dello stream HLS ufficiale: si leggono solo i primi 32 KB.</summary>
        private static async Task<((string title, string artist) song, string cover)?> RtlSongAsync(string url, CancellationToken ct)
        {
            var uri = new Uri(url);
            for (int depth = 0; depth < 3; depth++)
            {
                HlsPlaylist list;
                using (var r = await Net.GetHeadersAsync(uri, false, TimeSpan.FromSeconds(15), ct).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) return null;
                    var baseUri = r.RequestMessage?.RequestUri ?? uri;
                    list = HlsPlaylist.Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false), baseUri);
                }
                if (list.IsMaster) { uri = new Uri(list.Variants[0].Url); continue; }
                if (list.Segments.Count == 0) return null;
                using (var r = await Net.GetHeadersAsync(new Uri(list.Segments[list.Segments.Count - 1].Url), false, TimeSpan.FromSeconds(15), ct).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) return null;
                    var buf = new byte[32768];
                    int n = 0;
                    using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        int k;
                        while (n < buf.Length && (k = await s.ReadAsync(buf, n, buf.Length - n, ct).ConfigureAwait(false)) > 0) n += k;
                    }
                    var song = OnAir.SongFromRtlSegment(buf, n, out string cover);
                    if (song == null) return null;
                    return (song.Value, cover);
                }
            }
            return null;
        }

        public void Dispose() => Stop();
    }
}
