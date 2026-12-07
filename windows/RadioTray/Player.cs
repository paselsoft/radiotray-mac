using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace RadioTray
{
    internal enum PlayerState { Stopped, Connecting, Playing }

    /// <summary>
    /// Il lettore: risolve la playlist, si collega allo stream attraverso il proxy, decodifica e suona.
    /// Se lo stream cade si riconnette; se un server non va prova i successivi (playlist e server di riserva).
    /// Gli eventi arrivano sul thread dell'interfaccia.
    /// </summary>
    internal sealed class Player : IDisposable
    {
        private static readonly int[] ReconnectDelays = { 2, 5, 10, 15, 20, 30, 30, 30, 60, 60 };
        private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan PrebufferTime = TimeSpan.FromSeconds(1.5);
        private static readonly TimeSpan MaxBufferTime = TimeSpan.FromSeconds(6);

        private readonly SynchronizationContext _ui;
        private readonly Lazy<LocalRelay> _relay = new Lazy<LocalRelay>(() => new LocalRelay());   // aperto solo quando serve
        private CancellationTokenSource _session;
        private VolumeSampleProvider _volumeProvider;
        private int _volume = 80;
        private int _generation;

        // puntate: da che secondo si è partiti, quanti byte fanno un secondo, lunghezza del file e l'uscita (per la posizione)
        private double _startSeconds, _bytesPerSecond;
        private long _totalBytes;
        private string _bitrateUrl;
        private volatile WaveOutEvent _output;
        private int _outputBytesPerSecond;

        /// <summary>Puntata: il punto in ascolto, in secondi dall'inizio (0 per le dirette).</summary>
        public double Position
        {
            get
            {
                var o = _output;
                double played = 0;
                try { if (o != null && _outputBytesPerSecond > 0) played = o.GetPosition() / (double)_outputBytesPerSecond; } catch (Exception) { }
                return _startSeconds + played;
            }
        }

        /// <summary>Puntata: la durata in secondi, 0 se non si sa (dalla lunghezza del file e dal bitrate MP3).</summary>
        public double Duration => _bytesPerSecond > 0 && _totalBytes > 0 ? _totalBytes / _bytesPerSecond : 0;

        public PlayerState State { get; private set; } = PlayerState.Stopped;
        public string Format { get; private set; }

        public event Action<PlayerState> StateChanged;
        public event Action<string> TitleReceived;
        /// <summary>Copertina ufficiale del prossimo titolo (RDS).</summary>
        public event Action<string> CoverReceived;
        public event Action<string> StationNameReceived;
        /// <summary>Errore definitivo: il lettore si è fermato.</summary>
        public event Action<string> Failed;
        /// <summary>Messaggio informativo (per esempio "Connessione persa, riprovo…").</summary>
        public event Action<string> Notice;
        /// <summary>Una puntata (Play con finite) è arrivata alla fine: il lettore è già fermo.</summary>
        public event Action Finished;

        public Player(SynchronizationContext ui) { _ui = ui; }

        /// <summary>Uscita audio: numero del dispositivo waveOut, -1 = quella predefinita di Windows. Vale dalla prossima accensione.</summary>
        public int OutputDevice { get; set; } = -1;

        /// <summary>Le uscite audio del PC (nome e numero).</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private struct WaveOutCaps
        {
            public ushort Mid, Pid;
            public uint DriverVersion;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
            public uint Support;
        }

        [System.Runtime.InteropServices.DllImport("winmm.dll")]
        private static extern int waveOutGetNumDevs();

        [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "waveOutGetDevCapsW")]
        private static extern int waveOutGetDevCaps(UIntPtr device, out WaveOutCaps caps, int size);

        private static int DeviceCount
        {
            get { try { return waveOutGetNumDevs(); } catch (Exception) { return 0; } }
        }

        public static List<(int number, string name)> OutputDevices()
        {
            var list = new List<(int, string)>();
            try
            {
                int n = waveOutGetNumDevs();
                for (int i = 0; i < n; i++)
                {
                    if (waveOutGetDevCaps((UIntPtr)(uint)i, out var caps, System.Runtime.InteropServices.Marshal.SizeOf(typeof(WaveOutCaps))) == 0)
                        list.Add((i, caps.Name));
                }
            }
            catch (Exception e)
            {
                Log.Write("Uscite audio non leggibili: " + e.Message);
            }
            return list;
        }

        public int Volume
        {
            get => _volume;
            set
            {
                _volume = Math.Max(0, Math.Min(100, value));
                var vp = _volumeProvider;
                if (vp != null) vp.Volume = _volume / 100f;
            }
        }

        private void Post(int generation, Action action)
        {
            _ui.Post(_ =>
            {
                if (generation == _generation) action();
            }, null);
        }

        private void SetState(int generation, PlayerState state)
        {
            Post(generation, () =>
            {
                if (State == state) return;
                State = state;
                StateChanged?.Invoke(state);
            });
        }

        /// <summary>
        /// finite: una puntata di un podcast, che finisce (niente riconnessione quando lo stream si chiude);
        /// startSeconds: da dove cominciare (riprendi da dove eri, ±30 secondi).
        /// </summary>
        public void Play(string url, bool direct, IEnumerable<string> mirrors, bool finite = false, double startSeconds = 0)
        {
            Stop();
            if (url != _bitrateUrl) { _bitrateUrl = url; _bytesPerSecond = 0; _totalBytes = 0; }
            _startSeconds = finite ? Math.Max(0, startSeconds) : 0;
            int generation = ++_generation;
            var cts = new CancellationTokenSource();
            _session = cts;
            State = PlayerState.Connecting;
            StateChanged?.Invoke(State);
            var sources = new List<string> { url };
            sources.AddRange((mirrors ?? Enumerable.Empty<string>()).Where(m => m != url));
            Task.Run(() => RunAsync(generation, sources, direct, finite, cts.Token));
        }

        public void Stop()
        {
            _generation++;
            _session?.Cancel();
            _session = null;
            _volumeProvider = null;
            Format = null;
            if (State != PlayerState.Stopped)
            {
                State = PlayerState.Stopped;
                StateChanged?.Invoke(State);
            }
        }

        private sealed class Outcome
        {
            public bool Played;
            public string Error;
        }

        private async Task RunAsync(int generation, List<string> sources, bool direct, bool finite, CancellationToken ct)
        {
            // gli stream di ogni sorgente, risolti la prima volta che servono
            var resolved = new Dictionary<string, List<string>>();
            string good = null, lastError = null;
            bool everPlayed = false;
            int attempt = 0;
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    bool played = false;
                    var candidates = new List<string>();
                    foreach (var source in sources)
                    {
                        if (!resolved.TryGetValue(source, out var streams))
                        {
                            try
                            {
                                Log.Write($"Risoluzione di {source}");
                                streams = await StreamResolver.ResolveAsync(source, direct && source == sources[0], ct).ConfigureAwait(false);
                                resolved[source] = streams;
                            }
                            catch (NetException e)
                            {
                                Log.Write($"  {source}: {e.Message}");
                                lastError = e.Message;
                                continue;
                            }
                        }
                        candidates.AddRange(streams);
                    }
                    if (good != null) { candidates.Remove(good); candidates.Insert(0, good); }
                    foreach (var url in candidates.Distinct().ToList())
                    {
                        if (ct.IsCancellationRequested) return;
                        var outcome = await PlayOneAsync(generation, url, StreamResolver.IsHls(url), ct).ConfigureAwait(false);
                        if (ct.IsCancellationRequested) return;
                        if (outcome.Error != null) lastError = outcome.Error;
                        if (outcome.Played)
                        {
                            played = everPlayed = true;
                            good = url;
                            break;
                        }
                    }
                    if (!everPlayed)
                    {
                        Fail(generation, lastError ?? "Impossibile riprodurre la stazione");
                        return;
                    }
                    if (played && finite)
                    {
                        Log.Write("Puntata finita");
                        Post(generation, () => { Stop(); Finished?.Invoke(); });
                        return;
                    }
                    if (played) attempt = 0;   // ha suonato e poi è caduta: si ricomincia a contare
                    if (attempt >= ReconnectDelays.Length)
                    {
                        Fail(generation, "Connessione persa" + (lastError != null ? ": " + lastError : ""));
                        return;
                    }
                    int delay = ReconnectDelays[attempt++];
                    Log.Write($"Connessione persa ({lastError}), nuovo tentativo tra {delay} s");
                    if (attempt == 1) Post(generation, () => Notice?.Invoke($"Connessione persa ({lastError}), riprovo…"));
                    SetState(generation, PlayerState.Connecting);
                    resolved.Clear();   // la playlist potrebbe essere cambiata
                    await Task.Delay(TimeSpan.FromSeconds(delay), ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Log.Write("Errore inatteso nel lettore: " + e);
                Fail(generation, "Errore inatteso: " + e.Message);
            }
        }

        private void Fail(int generation, string message)
        {
            Log.Write("Lettore fermo: " + message);
            Post(generation, () =>
            {
                _session?.Cancel();
                _session = null;
                _volumeProvider = null;
                State = PlayerState.Stopped;
                StateChanged?.Invoke(State);
                Failed?.Invoke(message);
            });
        }

        /// <summary>Suona un indirizzo; se si scopre che è una playlist HLS si riparte in HLS.</summary>
        private async Task<Outcome> PlayOneAsync(int generation, string url, bool hls, CancellationToken ct)
        {
            bool switchToHls = false;
            var outcome = await PlayOnceAsync(generation, url, hls, ct, () => switchToHls = true).ConfigureAwait(false);
            if (!switchToHls || ct.IsCancellationRequested) return outcome;
            Log.Write("  è una playlist HLS: riparto in HLS");
            return await PlayOnceAsync(generation, url, true, ct, () => { }).ConfigureAwait(false);
        }

        /// <summary>Suona un indirizzo finché lo stream non finisce, cade o si cambia stazione.</summary>
        private async Task<Outcome> PlayOnceAsync(int generation, string url, bool hls, CancellationToken ct, Action needsHls)
        {
            var outcome = new Outcome();
            IStreamSource conn = null;
            AudioPipe pipe = null;
            IStreamDecoder decoder = null;
            WaveOutEvent output = null;
            string relayUrl = null;
            var decodeDone = new ManualResetEventSlim(false);
            try
            {
                SetState(generation, PlayerState.Connecting);
                try
                {
                    if (hls) conn = await HlsSource.OpenAsync(url, ct).ConfigureAwait(false);
                    else if (_startSeconds > 0)
                    {
                        // puntata da un punto preciso: serve il bitrate, che si legge dai primi byte del file
                        if (_bytesPerSecond <= 0) await ProbeBitrateAsync(url, ct).ConfigureAwait(false);
                        long from = _bytesPerSecond > 0 ? (long)(_startSeconds * _bytesPerSecond) : 0;
                        var sc = await StreamConnection.OpenAsync(url, ct, from).ConfigureAwait(false);
                        if (sc.RangeFrom == 0) _startSeconds = 0;   // il server non sa partire da metà: dall'inizio
                        else _startSeconds = sc.RangeFrom / _bytesPerSecond;
                        if (sc.TotalLength > 0) _totalBytes = sc.TotalLength;
                        conn = sc;
                    }
                    else conn = await StreamConnection.OpenAsync(url, ct).ConfigureAwait(false);
                }
                catch (NetException e)
                {
                    Log.Write($"  {url}: {e.Message}");
                    outcome.Error = e.Message;
                    return outcome;
                }
                if (!hls && AudioFormat.FromContentType(conn.ContentType) == AudioKind.Hls)
                {
                    needsHls();   // playlist HLS senza estensione .m3u8
                    return outcome;
                }
                if (conn.StationName != null) { string name = conn.StationName; Post(generation, () => StationNameReceived?.Invoke(name)); }
                conn.CoverReceived += cover => Post(generation, () => CoverReceived?.Invoke(cover));
                conn.TitleReceived += title => Post(generation, () => TitleReceived?.Invoke(title));

                pipe = new AudioPipe();
                var connection = conn;
                var thePipe = pipe;
                new Thread(() => connection.Pump(thePipe)) { IsBackground = true, Name = "RadioTray rete" }.Start();

                // il formato: dal Content-Type, controllato sui primi byte
                var head = pipe.Peek(16384, TimeSpan.FromSeconds(15), ct);
                ct.ThrowIfCancellationRequested();
                if (head.Length == 0)
                {
                    outcome.Error = conn.LastError != null ? conn.LastError : "La radio non manda audio";
                    return outcome;
                }
                if (conn is StreamConnection whole && whole.RangeFrom == 0 && whole.TotalLength > 0)
                {
                    // un file (puntata): bitrate e lunghezza per la durata e per i salti
                    int skip = Id3.LeadingTagsLength(head, head.Length);
                    var rest = new byte[head.Length - skip];
                    Buffer.BlockCopy(head, skip, rest, 0, rest.Length);
                    int kbps = AudioFormat.Mp3Bitrate(rest, rest.Length);
                    if (kbps > 0) { _bytesPerSecond = kbps * 125.0; _totalBytes = whole.TotalLength; }
                }
                var declared = AudioFormat.FromContentType(conn.ContentType);
                var sniffed = AudioFormat.Sniff(head, head.Length);
                var kind = sniffed != AudioKind.Unknown ? sniffed : declared;
                Log.Write($"  formato: dichiarato {declared}, riconosciuto {sniffed}");
                switch (kind)
                {
                    case AudioKind.Html:
                        outcome.Error = NetMessages.ForHtmlInsteadOfAudio(conn.ViaProxy);
                        return outcome;
                    case AudioKind.Hls:
                        if (!hls) { needsHls(); return outcome; }
                        outcome.Error = "Playlist HLS non riconosciuta";
                        return outcome;
                    case AudioKind.Ogg:
                    case AudioKind.Flac:
                        outcome.Error = $"Formato {(kind == AudioKind.Ogg ? "Ogg Vorbis/Opus" : "FLAC")} non ancora supportato su Windows: serve l'indirizzo MP3 o AAC della radio";
                        return outcome;
                }

                // decodificatore: MP3 con il codec di Windows, il resto (AAC) con Media Foundation dal ripetitore interno
                string decoderError = null;
                var opened = new ManualResetEventSlim(false);
                var decoderThread = new Thread(() =>
                {
                    try
                    {
                        if (kind == AudioKind.Mp3)
                        {
                            try
                            {
                                decoder = new Mp3StreamDecoder(thePipe.AsStream());
                            }
                            catch (Exception e) when (!ct.IsCancellationRequested)
                            {
                                Log.Write("  codec MP3 di Windows non disponibile (" + e.Message + "), provo Media Foundation");
                            }
                        }
                        if (decoder == null)
                        {
                            string ext = kind == AudioKind.Mp3 ? "mp3" : "aac";
                            string mime = kind == AudioKind.Mp3 ? "audio/mpeg" : "audio/aac";
                            relayUrl = _relay.Value.Register(thePipe, ext, mime);
                            decoder = new MediaFoundationDecoder(relayUrl);
                        }
                    }
                    catch (Exception e)
                    {
                        decoderError = e.Message;
                    }
                    finally
                    {
                        opened.Set();
                    }
                }) { IsBackground = true, Name = "RadioTray apertura" };
                decoderThread.Start();
                if (!WaitHandle(opened.WaitHandle, TimeSpan.FromSeconds(25), ct))
                {
                    ct.ThrowIfCancellationRequested();
                    outcome.Error = "Il decodificatore audio non parte (tempo scaduto)";
                    return outcome;
                }
                if (decoder == null)
                {
                    outcome.Error = "Impossibile decodificare l'audio: " + (decoderError ?? "errore sconosciuto");
                    Log.Write("  " + outcome.Error);
                    return outcome;
                }
                Format = $"{(kind == AudioKind.Mp3 ? "MP3" : "AAC")}{(hls ? " (HLS)" : "")}{(conn.Bitrate != null ? " " + conn.Bitrate + " kbps" : "")}";
                Log.Write($"  decodifica con {decoder.Name}: {decoder.WaveFormat}");

                // decodifica → buffer di qualche secondo → uscita audio
                var buffered = new BufferedWaveProvider(decoder.WaveFormat)
                {
                    BufferDuration = TimeSpan.FromSeconds(10),
                    DiscardOnBufferOverflow = true,
                    ReadFully = true,
                };
                var dec = decoder;
                new Thread(() =>
                {
                    var chunk = new byte[dec.WaveFormat.AverageBytesPerSecond / 4 + 4096];
                    try
                    {
                        while (!ct.IsCancellationRequested)
                        {
                            while (buffered.BufferedDuration > MaxBufferTime && !ct.IsCancellationRequested) Thread.Sleep(50);
                            int n = dec.Read(chunk, 0, chunk.Length);
                            if (n <= 0) break;
                            buffered.AddSamples(chunk, 0, n);
                        }
                    }
                    catch (Exception e) when (!ct.IsCancellationRequested)
                    {
                        Log.Write("  errore di decodifica: " + e.Message);
                    }
                    catch (Exception) { }
                    decodeDone.Set();
                }) { IsBackground = true, Name = "RadioTray decodifica" }.Start();

                var until = DateTime.UtcNow + TimeSpan.FromSeconds(20);
                while (buffered.BufferedDuration < PrebufferTime && !decodeDone.IsSet && DateTime.UtcNow < until)
                    await Task.Delay(100, ct).ConfigureAwait(false);
                if (buffered.BufferedDuration == TimeSpan.Zero)
                {
                    outcome.Error = conn.LastError ?? "La radio non manda audio";
                    return outcome;
                }

                var volume = new VolumeSampleProvider(buffered.ToSampleProvider()) { Volume = _volume / 100f };
                int device = OutputDevice;
                if (device >= DeviceCount) device = -1;   // scollegata nel frattempo: quella predefinita
                output = new WaveOutEvent { DesiredLatency = 300, NumberOfBuffers = 3, DeviceNumber = device };
                var pcm16 = new SampleToWaveProvider16(volume);
                output.Init(pcm16);
                output.Play();
                _outputBytesPerSecond = pcm16.WaveFormat.AverageBytesPerSecond;
                _output = output;
                Post(generation, () => _volumeProvider = volume);
                outcome.Played = true;
                SetState(generation, PlayerState.Playing);
                Log.Write("  in riproduzione");

                // finché suona: si controlla che arrivino dati
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(250, ct).ConfigureAwait(false);
                    if (decodeDone.IsSet && buffered.BufferedBytes == 0)
                    {
                        outcome.Error = conn.LastError ?? "lo stream si è interrotto";
                        break;
                    }
                    if (conn.SinceLastData > StallTimeout)
                    {
                        outcome.Error = "la radio non manda più dati";
                        Log.Write("  " + outcome.Error);
                        break;
                    }
                    if (output.PlaybackState == PlaybackState.Stopped)
                    {
                        outcome.Error = "l'uscita audio si è fermata";
                        Log.Write("  " + outcome.Error);
                        break;
                    }
                }
                return outcome;
            }
            catch (OperationCanceledException)
            {
                return outcome;
            }
            finally
            {
                if (_output == output) _output = null;
                try { output?.Stop(); } catch (Exception) { }
                try { output?.Dispose(); } catch (Exception) { }
                pipe?.Abort();
                conn?.Dispose();
                if (relayUrl != null) _relay.Value.Unregister(relayUrl);
                // il decodificatore si chiude quando ha smesso di leggere (Media Foundation non ama le chiusure a metà)
                var d = decoder;
                if (d != null)
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        decodeDone.Wait(TimeSpan.FromSeconds(5));
                        try { d.Dispose(); } catch (Exception) { }
                    });
                }
            }
        }

        /// <summary>Il bitrate della puntata dai primi byte del file, prima di partire da metà.</summary>
        private async Task ProbeBitrateAsync(string url, CancellationToken ct)
        {
            try
            {
                using (var r = await Net.GetHeadersAsync(new Uri(url), false, TimeSpan.FromSeconds(20), ct).ConfigureAwait(false))
                {
                    if (!r.IsSuccessStatusCode) return;
                    var buf = new byte[262144];   // l'eventuale tag ID3 con la copertina, poi i primi frame
                    int n = 0, k;
                    using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        while (n < buf.Length && (k = await s.ReadAsync(buf, n, buf.Length - n, ct).ConfigureAwait(false)) > 0) n += k;
                    int skip = Id3.LeadingTagsLength(buf, n);
                    var rest = new byte[n - skip];
                    Buffer.BlockCopy(buf, skip, rest, 0, rest.Length);
                    int kbps = AudioFormat.Mp3Bitrate(rest, rest.Length);
                    if (kbps > 0) _bytesPerSecond = kbps * 125.0;
                    if ((r.Content.Headers.ContentLength ?? 0) > 0) _totalBytes = r.Content.Headers.ContentLength.Value;
                    Log.Write($"  puntata: {kbps} kbps, {_totalBytes} byte");
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { Log.Write("  bitrate della puntata non letto: " + e.Message); }
        }

        private static bool WaitHandle(WaitHandle handle, TimeSpan timeout, CancellationToken ct) =>
            System.Threading.WaitHandle.WaitAny(new[] { handle, ct.WaitHandle }, timeout) == 0;

        public void Dispose()
        {
            Stop();
            if (_relay.IsValueCreated) _relay.Value.Dispose();
        }
    }
}
