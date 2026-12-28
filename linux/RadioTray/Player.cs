using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    internal enum PlayerState { Stopped, Connecting, Playing }

    /// <summary>
    /// Suona una stazione, o una puntata che ha una fine, con mpv: prova l'indirizzo, poi quelli di riserva; se la radio cade si ricollega da solo con
    /// attese sempre più lunghe. Se mpv si blocca o il suono si ferma senza che la radio cada, riavvia mpv. Gli eventi arrivano sul thread dell'interfaccia.
    /// </summary>
    internal sealed class Player : IDisposable
    {
        private const int Reconnects = 12;
        private const int CheckSeconds = 2, AudioStalled = 6, RadioStalled = 16;   // ogni quanto si guarda se il suono va avanti, e dopo quanto lo si dà per fermo
        private string _output;   // uscita audio da preferire dopo un blocco dell'audio
        private readonly SynchronizationContext _ui;
        private readonly SemaphoreSlim _starting = new SemaphoreSlim(1, 1);
        private CancellationTokenSource _session;
        private Mpv _mpv;
        private volatile TaskCompletionSource<bool> _started;   // vero = suona
        private volatile TaskCompletionSource<string> _ended;   // il motivo della fine
        private int _volume = 80;
        private string _lastMeta;
        private int _messages;   // i messaggi di mpv nel registro hanno un limite

        public PlayerState State { get; private set; } = PlayerState.Stopped;
        /// <summary>"MP3 128 kbps" di quello che suona, null se non si sa.</summary>
        public string Format { get; private set; }

        public event Action<PlayerState> StateChanged;
        public event Action<string> TitleReceived;
        /// <summary>Titolo, artista e copertina mandati insieme dalla radio (RDS).</summary>
        public event Action<string, string, string> SongReceived;
        public event Action<string> Failed;
        public event Action<string> Notice;
        /// <summary>Una puntata è arrivata alla fine; se chi ascolta non fa partire altro, il lettore si ferma.</summary>
        public event Action Finished;
        /// <summary>Il punto della puntata, ogni secondo.</summary>
        public event Action Moved;

        private const string EndOfStream = "Connessione interrotta dalla radio";
        private volatile bool _finite;   // una puntata, non una radio
        /// <summary>Punto e durata della puntata, in secondi (durata 0 = non si sa ancora).</summary>
        public double Position { get; private set; }
        public double Duration { get; private set; }

        public Player(SynchronizationContext ui) { _ui = ui; }

        public int Volume
        {
            get => _volume;
            set
            {
                _volume = Math.Clamp(value, 0, 100);
                var mpv = _mpv;
                if (mpv != null) _ = Quietly(mpv.Command("set_property", "volume", _volume));
            }
        }

        private static async Task Quietly(Task t) { try { await t.ConfigureAwait(false); } catch (Exception e) { Log.Write("mpv: " + e.Message); } }

        /// <param name="finite">una puntata: ha una fine, un punto e una durata</param>
        public void Play(string url, bool direct, List<string> mirrors, bool finite = false, double start = 0)
        {
            _session?.Cancel();
            _finite = finite;
            Position = start;
            Duration = 0;
            var cts = _session = new CancellationTokenSource();
            Format = null;
            _lastMeta = null;
            SetState(PlayerState.Connecting);
            var addresses = new List<string> { url };
            addresses.AddRange(mirrors);
            Task.Run(() => Run(addresses, direct, cts.Token));
        }

        public void Stop()
        {
            _session?.Cancel();
            _session = null;
            Format = null;
            var mpv = _mpv;
            if (mpv != null) _ = Quietly(Send(mpv, "stop"));   // se è bloccato si chiude: altrimenti riprenderebbe a suonare da solo
            SetState(PlayerState.Stopped);
        }

        /// <summary>Per quando non si sente niente: scrive nel registro come sta l'audio, chiude mpv e fa riaprire al server audio
        /// la scheda del computer. In VirtualBox può restare muta anche se per il sistema sta suonando, e solo così si riprende.</summary>
        public async Task RestartAudio()
        {
            var mpv = _mpv;
            if (mpv == null) return;
            var state = new List<string>();
            foreach (string p in new[] { "current-ao", "audio-pts", "volume", "mute", "ao-volume", "ao-mute", "pause", "paused-for-cache", "demuxer-cache-duration", "audio-out-params/samplerate", "audio-out-params/format" })
                state.Add(p + "=" + (await mpv.Get(p).ConfigureAwait(false) ?? "?"));
            Log.Write("Riavvio dell'audio chiesto dal menu: " + string.Join(", ", state));
            Log.Write("Uscite del computer: " + await Pactl("list short sinks").ConfigureAwait(false));
            Discard(mpv, "chiesto dal menu");
            await Task.Delay(300).ConfigureAwait(false);
            string closed = await Pactl("suspend-sink @DEFAULT_SINK@ 1").ConfigureAwait(false);
            await Task.Delay(1000).ConfigureAwait(false);
            string state2 = await Pactl("list short sinks").ConfigureAwait(false);
            await Pactl("suspend-sink @DEFAULT_SINK@ 0").ConfigureAwait(false);
            Log.Write($"Scheda audio chiusa e riaperta: {closed} {state2}");
        }

        private static async Task<string> Pactl(string arguments)
        {
            try
            {
                using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("pactl", arguments) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }))
                using (var timer = new CancellationTokenSource(3000))
                {
                    try { return (await p.StandardOutput.ReadToEndAsync(timer.Token).ConfigureAwait(false)).Trim().Replace("\n", "; ").Replace("\t", " "); }
                    catch (OperationCanceledException) { p.Kill(); return "il server audio non risponde"; }
                }
            }
            catch (System.ComponentModel.Win32Exception) { return "pactl non installato"; }
        }

        /// <summary>Va a un punto della puntata che sta suonando.</summary>
        public void SeekTo(double seconds)
        {
            var mpv = _mpv;
            if (mpv == null || !_finite) return;
            Position = seconds;
            _ = Quietly(mpv.Command("seek", seconds, "absolute"));
        }

        /// <summary>Segue il punto della puntata finché suona.</summary>
        private async Task Follow(Mpv mpv, TaskCompletionSource<string> ended, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && !ended.Task.IsCompleted)
            {
                double before = Position;
                object at = await mpv.Get("time-pos").ConfigureAwait(false), length = await mpv.Get("duration").ConfigureAwait(false);
                Post(ct, () =>
                {
                    if (length is double l && l > 0) Duration = l;
                    if (at is double p && p >= 0 && Position == before) Position = p;   // se intanto si è saltato altrove, questo è vecchio
                    Moved?.Invoke();
                });
                await Task.Delay(1000, ct).ContinueWith(_ => { }, TaskScheduler.Default).ConfigureAwait(false);
            }
        }

        private void SetState(PlayerState s)
        {
            if (State == s) return;
            State = s;
            StateChanged?.Invoke(s);
        }

        private void Post(CancellationToken ct, Action action) => _ui.Post(_ => { if (!ct.IsCancellationRequested) action(); }, null);

        private async Task<Mpv> Ensure()
        {
            await _starting.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_mpv != null) return _mpv;
                var mpv = await Mpv.StartAsync(_volume, _output).ConfigureAwait(false);
                mpv.Event += OnEvent;
                mpv.Exited += () =>
                {
                    Log.Write("mpv si è chiuso");
                    if (_mpv == mpv) _mpv = null;
                    _started?.TrySetResult(false);
                    _ended?.TrySetResult("mpv si è chiuso");
                };
                await mpv.Command("observe_property", 1, "metadata").ConfigureAwait(false);
                await mpv.Command("request_log_messages", "warn").ConfigureAwait(false);
                Log.Write("mpv " + await mpv.Get("mpv-version").ConfigureAwait(false));
                return _mpv = mpv;
            }
            finally { _starting.Release(); }
        }

        /// <summary>Chiude mpv: al prossimo ascolto ne parte uno nuovo.</summary>
        private void Discard(Mpv mpv, string why)
        {
            Log.Write("Riavvio mpv: " + why);
            if (_mpv == mpv) _mpv = null;
            mpv.Dispose();
            _started?.TrySetResult(false);
            _ended?.TrySetResult(why);
        }

        /// <summary>Un comando; se mpv non risponde lo si chiude, e l'errore fa riprovare con uno nuovo.</summary>
        private async Task Send(Mpv mpv, params object[] command)
        {
            try { await mpv.Command(command).ConfigureAwait(false); }
            catch (TimeoutException)
            {
                Discard(mpv, "non risponde");
                throw new NetException("Il lettore audio si era bloccato");
            }
        }

        /// <summary>Mentre suona: il tempo ascoltato deve andare avanti. Se si ferma, mpv si riavvia e la radio riparte.</summary>
        private async Task Watch(Mpv mpv, TaskCompletionSource<string> ended, CancellationToken ct)
        {
            double last = -1;
            long moved = Environment.TickCount64, checkedAt = moved;
            while (!ct.IsCancellationRequested && !ended.Task.IsCompleted)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(CheckSeconds), ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
                if (ended.Task.IsCompleted) return;
                object time;
                try { time = await mpv.Command("get_property", "audio-pts").ConfigureAwait(false); }
                catch (NetException) { time = null; }   // in questo momento non suona niente
                catch (TimeoutException) { if (!ct.IsCancellationRequested && !ended.Task.IsCompleted) Discard(mpv, "non risponde"); return; }
                long now = Environment.TickCount64;
                // il computer (o la macchina virtuale) è stato sospeso: si ricomincia a contare
                if (now - checkedAt > 10000 * CheckSeconds) moved = now;
                checkedAt = now;
                if (time is double t && Math.Abs(t - last) > 0.01) { last = t; moved = now; continue; }
                if (now - moved < AudioStalled * 1000L) continue;
                object waiting = await mpv.Get("paused-for-cache").ConfigureAwait(false), ready = await mpv.Get("demuxer-cache-duration").ConfigureAwait(false), output = await mpv.Get("current-ao").ConfigureAwait(false);
                if (ct.IsCancellationRequested || ended.Task.IsCompleted) return;
                bool audio = !(waiting is bool w && w) && ready is double r && r > 1;   // i dati ci sono: è ferma l'uscita audio
                if (!audio && now - moved < RadioStalled * 1000L) continue;   // la rete può riprendersi da sola
                Log.Write($"Il suono è fermo da {(now - moved) / 1000} s: uscita {output ?? "nessuna"}, scorta {(ready is double q ? q.ToString("0.0") : "?")} s, in attesa della rete: {(waiting is true ? "sì" : "no")}");
                if (audio) _output = output as string == "pulse" ? "pipewire,alsa,pulse" : "pulse,alsa,pipewire";
                Discard(mpv, audio ? "l'uscita audio si è fermata" : "la radio non manda più niente");
                return;
            }
        }

        private void OnEvent(string name, Dictionary<string, object> d)
        {
            switch (name)
            {
                case "playback-restart":
                    _started?.TrySetResult(true);
                    break;
                case "end-file":
                    string reason = d.TryGetValue("reason", out var r) ? r as string : null;
                    if (reason == "stop" || reason == "redirect") break;   // cambiata da noi, o una playlist che porta altrove
                    string error = d.TryGetValue("file_error", out var fe) ? fe as string : null;
                    _ended?.TrySetResult(reason == "error" ? Describe(error) : EndOfStream);
                    _started?.TrySetResult(false);
                    break;
                case "log-message":
                    if (d.TryGetValue("text", out var text) && text is string t && _messages++ < 200) Log.Write($"  mpv ({(d.TryGetValue("prefix", out var p) ? p : "")}): {t.Trim()}");
                    break;
                case "property-change":
                    if (d.TryGetValue("data", out var data) && data is Dictionary<string, object> meta) OnMetadata(meta);
                    break;
            }
        }

        private static string Describe(string error)
        {
            switch (error)
            {
                case "loading failed": return "La radio non risponde o ha cambiato indirizzo";
                case "audio output initialization failed": return "Nessuna uscita audio disponibile (altoparlanti o cuffie)";
                case "unrecognized file format":
                case "no audio or video data played": return "Quello che manda la radio non è audio riconosciuto";
                default: return "La radio si è interrotta" + (error == null ? "" : " (" + error + ")");
            }
        }

        private void OnMetadata(Dictionary<string, object> meta)
        {
            var session = _session;
            if (session == null || _finite) return;   // i dati di una puntata non sono un brano
            // RDS e simili: un campo con tutti i dati del brano, in JSON
            foreach (var v in meta.Values.OfType<string>().Where(v => v.StartsWith('{')))
            {
                var song = TrackInfo.StationSongFromData(Encoding.UTF8.GetBytes(v));
                if (song == null) continue;
                if (v == _lastMeta) return;
                _lastMeta = v;
                Post(session.Token, () => SongReceived?.Invoke(song.Value.title, song.Value.artist, song.Value.cover));
                return;
            }
            string S(string key) => meta.FirstOrDefault(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)).Value as string;
            string title = S("icy-title");
            if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(S("title")))
                title = string.IsNullOrWhiteSpace(S("artist")) ? S("title") : S("artist") + " - " + S("title");
            if (string.IsNullOrWhiteSpace(title) || title == _lastMeta) return;
            _lastMeta = title;
            Post(session.Token, () => TitleReceived?.Invoke(title));
        }

        private async Task Run(List<string> addresses, bool direct, CancellationToken ct)
        {
            bool everPlayed = false;
            int failures = 0;
            string problem = null;
            bool finite = _finite;
            double lastEnd = -1;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    foreach (string address in addresses)
                    {
                        List<string> urls;
                        try { urls = await StreamResolver.ResolveAsync(address, direct, ct).ConfigureAwait(false); }
                        catch (NetException e) { problem = e.Message; Log.Write($"  {address}: {problem}"); continue; }
                        foreach (string url in urls)
                        {
                            string error;
                            Action played = () => { everPlayed = true; failures = 0; };
                            try { error = await PlayOne(url, ct, played).ConfigureAwait(false); }
                            catch (NetException e) when (_mpv == null)   // mpv bloccato o chiuso: subito un altro tentativo con uno nuovo
                            {
                                Log.Write("  " + e.Message + ", riprovo");
                                ct.ThrowIfCancellationRequested();
                                error = await PlayOne(url, ct, played).ConfigureAwait(false);
                            }
                            ct.ThrowIfCancellationRequested();
                            if (finite && error == EndOfStream)
                            {
                                // finita davvero, o caduta la rete? Se riprendendo si ferma allo stesso punto, è finita (la durata può essere una stima)
                                if (Duration <= 0 || Position > Duration - 15 || Math.Abs(Position - lastEnd) < 5) { Post(ct, () => { Finished?.Invoke(); if (!ct.IsCancellationRequested) Stop(); }); return; }
                                lastEnd = Position;
                            }
                            problem = error;
                            Log.Write($"  {url}: {error}");
                            if (everPlayed) break;
                        }
                        if (everPlayed) break;   // si riparte dal primo indirizzo, dopo una pausa
                    }
                    if (!everPlayed || ++failures > Reconnects) break;
                    if (failures == 1) Post(ct, () => { Format = null; SetState(PlayerState.Connecting); });
                    if (failures == 3) { string p = problem; Post(ct, () => Notice?.Invoke(p + ": riprovo")); }
                    await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 1 << Math.Min(failures - 1, 5))), ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is NetException || e is TimeoutException) { problem = e.Message; }
            string text = finite ? "La puntata non si riesce ad ascoltare: riprova tra poco" : problem ?? "La radio non risponde";
            Post(ct, () => { Stop(); Failed?.Invoke(text); });
        }

        /// <summary>Suona un indirizzo finché dura; restituisce il motivo della fine.</summary>
        private async Task<string> PlayOne(string url, CancellationToken ct, Action onPlaying)
        {
            var mpv = await Ensure().ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ended = ended;
            _started = started;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Send(mpv, "set_property", "start", _finite && Position > 0 ? Position.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "none").ConfigureAwait(false);
            await Send(mpv, "loadfile", url, "replace").ConfigureAwait(false);   // senza "stop" prima: chiuderebbe l'uscita audio
            bool ok;
            try { ok = await started.Task.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false); }
            catch (TimeoutException) { return "La radio non risponde (tempo scaduto)"; }
            if (!ok) return await ended.Task.ConfigureAwait(false);
            onPlaying();
            Log.Write($"  in onda dopo {clock.Elapsed.TotalSeconds:0.0} s, uscita {await mpv.Get("current-ao").ConfigureAwait(false)}");
            Post(ct, () => SetState(PlayerState.Playing));
            if (_finite) _ = Quietly(Follow(mpv, ended, ct));
            _ = Quietly(ReadFormat(mpv, ct));
            _ = Quietly(Watch(mpv, ended, ct));
            return await ended.Task.WaitAsync(ct).ConfigureAwait(false);
        }

        private async Task ReadFormat(Mpv mpv, CancellationToken ct)
        {
            await Task.Delay(2500, ct).ContinueWith(_ => { }, TaskScheduler.Default).ConfigureAwait(false);   // il bitrate si sa dopo un po'
            if (ct.IsCancellationRequested) return;
            string codec = await mpv.Get("audio-codec-name").ConfigureAwait(false) as string;
            double rate = await mpv.Get("audio-bitrate").ConfigureAwait(false) is double b ? b : 0;
            string icy = await mpv.Get("metadata/by-key/icy-br").ConfigureAwait(false) as string;
            int kbps = int.TryParse((icy ?? "").Split(',')[0], out int n) && n > 0 ? n : (int)Math.Round(rate / 1000 / 8) * 8;
            if (codec == null) return;
            string text = codec.ToUpperInvariant() + (kbps > 0 ? $" {kbps} kbps" : "");
            Post(ct, () => { Format = text; StateChanged?.Invoke(State); });
        }

        public void Dispose()
        {
            _session?.Cancel();
            var mpv = _mpv;
            _mpv = null;
            mpv?.Dispose();
        }
    }
}
