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
        private enum Kind { Gedi, RadioItalia, Rai }

        private readonly SynchronizationContext _ui;
        private CancellationTokenSource _cts;

        /// <summary>Artista vuoto = nome del programma.</summary>
        public event Action<string, string, string> Song;   // titolo, artista, copertina
        /// <summary>Programma in onda (Rai, Radio Italia senza brano) e la sua immagine; null se non si sa.</summary>
        public event Action<string, string> Program;
        /// <summary>Programma successivo (Rai) e la sua ora di inizio, in ora locale; null se non si sa.</summary>
        public event Action<string, DateTime> NextProgram;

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
                                DateTime nextLocal = next == null ? default : nextUtc.ToLocalTime();
                                string pkey = program + "\n" + pcover + "\n" + next + "\n" + nextLocal.Ticks;
                                if (pkey != last && !ct.IsCancellationRequested)
                                {
                                    last = pkey;
                                    _ui.Post(_ =>
                                    {
                                        if (ct.IsCancellationRequested) return;
                                        NextProgram?.Invoke(next, nextLocal);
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

        public void Dispose() => Stop();
    }
}
