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
    /// Suona una stazione con mpv: prova l'indirizzo, poi quelli di riserva; se la radio cade si ricollega da solo con
    /// attese sempre più lunghe. Gli eventi arrivano sul thread dell'interfaccia.
    /// </summary>
    internal sealed class Player : IDisposable
    {
        private const int Reconnects = 12;
        private readonly SynchronizationContext _ui;
        private readonly SemaphoreSlim _starting = new SemaphoreSlim(1, 1);
        private CancellationTokenSource _session;
        private Mpv _mpv;
        private volatile TaskCompletionSource<bool> _started;   // vero = suona
        private volatile TaskCompletionSource<string> _ended;   // il motivo della fine
        private int _volume = 80;
        private string _lastMeta;

        public PlayerState State { get; private set; } = PlayerState.Stopped;
        /// <summary>"MP3 128 kbps" di quello che suona, null se non si sa.</summary>
        public string Format { get; private set; }

        public event Action<PlayerState> StateChanged;
        public event Action<string> TitleReceived;
        /// <summary>Titolo, artista e copertina mandati insieme dalla radio (RDS).</summary>
        public event Action<string, string, string> SongReceived;
        public event Action<string> Failed;
        public event Action<string> Notice;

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

        public void Play(string url, bool direct, List<string> mirrors)
        {
            _session?.Cancel();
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
            if (mpv != null) _ = Quietly(mpv.Command("stop"));
            SetState(PlayerState.Stopped);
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
                var mpv = await Mpv.StartAsync(_volume).ConfigureAwait(false);
                mpv.Event += OnEvent;
                mpv.Exited += () =>
                {
                    Log.Write("mpv si è chiuso");
                    if (_mpv == mpv) _mpv = null;
                    _started?.TrySetResult(false);
                    _ended?.TrySetResult("mpv si è chiuso");
                };
                await mpv.Command("observe_property", 1, "metadata").ConfigureAwait(false);
                Log.Write("mpv " + await mpv.Get("mpv-version").ConfigureAwait(false));
                return _mpv = mpv;
            }
            finally { _starting.Release(); }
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
                    _ended?.TrySetResult(reason == "error" ? Describe(error) : "Connessione interrotta dalla radio");
                    _started?.TrySetResult(false);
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
            if (session == null) return;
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
                            string error = await PlayOne(url, ct, () => { everPlayed = true; failures = 0; }).ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();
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
            string text = problem ?? "La radio non risponde";
            Post(ct, () => { Stop(); Failed?.Invoke(text); });
        }

        /// <summary>Suona un indirizzo finché dura; restituisce il motivo della fine.</summary>
        private async Task<string> PlayOne(string url, CancellationToken ct, Action onPlaying)
        {
            var mpv = await Ensure().ConfigureAwait(false);
            await mpv.Command("stop").ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ended = ended;
            _started = started;
            await mpv.Command("loadfile", url).ConfigureAwait(false);
            bool ok;
            try { ok = await started.Task.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false); }
            catch (TimeoutException) { return "La radio non risponde (tempo scaduto)"; }
            if (!ok) return await ended.Task.ConfigureAwait(false);
            onPlaying();
            Post(ct, () => SetState(PlayerState.Playing));
            _ = Quietly(ReadFormat(mpv, ct));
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
