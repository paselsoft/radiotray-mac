using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    /// <summary>Il programma mpv, avviato una volta e comandato con messaggi JSON su un socket privato dell'utente.</summary>
    internal sealed class Mpv : IDisposable
    {
        private static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
        private readonly Process _process;
        private readonly Socket _socket;
        private readonly NetworkStream _stream;
        private readonly SemaphoreSlim _write = new SemaphoreSlim(1, 1);
        private readonly ConcurrentDictionary<int, TaskCompletionSource<object>> _waiting = new ConcurrentDictionary<int, TaskCompletionSource<object>>();
        private int _id;
        private bool _closed;

        /// <summary>Un evento di mpv (nome e contenuto), sul thread di lettura.</summary>
        public event Action<string, Dictionary<string, object>> Event;
        public event Action Exited;

        public static string SocketPath => Path.Combine(RuntimeFolder, "radiotray-mpv.sock");

        /// <summary>Cartella privata dell'utente per i socket.</summary>
        public static string RuntimeFolder
        {
            get
            {
                string dir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
                dir = Path.Combine(AppPaths.Folder, "run");
                Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return dir;
            }
        }

        private Mpv(Process process, Socket socket)
        {
            _process = process;
            _socket = socket;
            _stream = new NetworkStream(socket, true);
        }

        /// <summary>Un mpv rimasto da un'app chiusa male continuerebbe a suonare: gli si chiede di uscire.</summary>
        private static async Task CloseLeftover()
        {
            if (!File.Exists(SocketPath)) return;
            try
            {
                using (var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
                {
                    await s.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath)).ConfigureAwait(false);
                    await s.SendAsync(Encoding.ASCII.GetBytes("{\"command\":[\"quit\"]}\n")).ConfigureAwait(false);
                    await Task.Delay(300).ConfigureAwait(false);
                }
            }
            catch (SocketException) { }
            try { File.Delete(SocketPath); } catch (IOException) { }
        }

        /// <summary>output: le uscite audio da provare in ordine ("pulse,alsa"); null = quella che sceglie mpv.</summary>
        public static async Task<Mpv> StartAsync(int volume, string output = null)
        {
            await CloseLeftover().ConfigureAwait(false);
            var info = new ProcessStartInfo("mpv") { UseShellExecute = false, RedirectStandardInput = true };
            foreach (string a in new[]
            {
                "--no-config", "--idle=yes", "--no-video", "--audio-display=no", "--no-terminal", "--load-scripts=no", "--ytdl=no", "--input-media-keys=no",
                "--input-ipc-server=" + SocketPath, "--user-agent=" + Net.UserAgent, "--audio-client-name=RadioTray", "--title=RadioTray",
                // una scorta di audio: la rete e le macchine virtuali hanno piccoli vuoti
                "--cache=yes", "--demuxer-readahead-secs=30", "--demuxer-max-bytes=8MiB", "--demuxer-max-back-bytes=0", "--cache-pause-wait=2", "--audio-buffer=0.5",
                // l'uscita audio resta la stessa per tutte le radio: in VirtualBox chiuderla e riaprirla subito può lasciare il computer muto
                "--gapless-audio=yes", "--audio-samplerate=48000", "--audio-channels=stereo", "--audio-format=float",
                "--network-timeout=20", "--volume=" + volume,
            }) info.ArgumentList.Add(a);
            if (output != null) info.ArgumentList.Add("--ao=" + output);
            string extra = Environment.GetEnvironmentVariable("RADIOTRAY_MPV_OPTIONS");   // per le prove (per esempio --ao=null)
            if (!string.IsNullOrEmpty(extra)) foreach (string a in extra.Split(' ', StringSplitOptions.RemoveEmptyEntries)) info.ArgumentList.Add(a);
            // mpv guarda solo http_proxy, anche per gli indirizzi https
            string proxy = Net.ProxyFor(new Uri("https://ice1.somafm.com/"));
            if (proxy != null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("http_proxy"))) info.Environment["http_proxy"] = proxy;
            Process process;
            try { process = Process.Start(info); }
            catch (System.ComponentModel.Win32Exception) { throw new NetException("Manca il programma mpv, che serve per l'audio: installalo con il gestore dei pacchetti"); }
            process.StandardInput.Close();
            for (int i = 0; i < 100; i++)
            {
                if (process.HasExited) break;
                var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                try
                {
                    await socket.ConnectAsync(new UnixDomainSocketEndPoint(SocketPath)).ConfigureAwait(false);
                    File.SetUnixFileMode(SocketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    var mpv = new Mpv(process, socket);
                    _ = Task.Run(mpv.ReadLoop);
                    return mpv;
                }
                catch (SocketException) { socket.Dispose(); }
                await Task.Delay(50).ConfigureAwait(false);
            }
            if (!process.HasExited) process.Kill();
            throw new NetException("mpv non si avvia" + (process.HasExited ? $" (codice {process.ExitCode})" : ""));
        }

        private async Task ReadLoop()
        {
            var line = new MemoryStream();
            var buffer = new byte[16384];
            try
            {
                int n;
                while ((n = await _stream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                    for (int i = 0; i < n; i++)
                    {
                        if (buffer[i] != (byte)'\n') { line.WriteByte(buffer[i]); continue; }
                        Handle(line.ToArray());
                        line.SetLength(0);
                    }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            foreach (var w in _waiting.Values) w.TrySetException(new NetException("mpv si è chiuso"));
            if (!_closed) Exited?.Invoke();
        }

        private void Handle(byte[] bytes)
        {
            string text;
            // alcune radio mandano i titoli in Latin-1 e mpv li passa così come sono
            try { text = Strict.GetString(bytes); } catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(bytes); }
            Dictionary<string, object> d;
            try { d = Json.Parse(text) as Dictionary<string, object>; }
            catch (Json.JsonException) { return; }
            if (d == null) return;
            if (d.TryGetValue("event", out var ev) && ev is string name) { Event?.Invoke(name, d); return; }
            if (d.TryGetValue("request_id", out var id) && id is double k && _waiting.TryRemove((int)k, out var tcs))
            {
                string error = d.TryGetValue("error", out var e) ? e as string : null;
                if (error == "success") tcs.TrySetResult(d.TryGetValue("data", out var data) ? data : null);
                else tcs.TrySetException(new NetException("mpv: " + error));
            }
        }

        public async Task<object> Command(params object[] command)
        {
            int id = Interlocked.Increment(ref _id);
            var tcs = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting[id] = tcs;
            // Json.Write va a capo: mpv vuole una riga sola
            string json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object> { ["command"] = command, ["request_id"] = id });
            await _write.WaitAsync().ConfigureAwait(false);
            try { await _stream.WriteAsync(Encoding.UTF8.GetBytes(json + "\n")).ConfigureAwait(false); }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException) { _waiting.TryRemove(id, out _); throw new NetException("mpv si è chiuso"); }
            finally { _write.Release(); }
            try { return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
            catch (TimeoutException) { _waiting.TryRemove(id, out _); throw; }
        }

        /// <summary>Il valore di una proprietà, null se in questo momento non c'è.</summary>
        public async Task<object> Get(string property)
        {
            try { return await Command("get_property", property).ConfigureAwait(false); }
            catch (NetException) { return null; }
            catch (TimeoutException) { return null; }
        }

        public void Dispose()
        {
            _closed = true;
            _stream.Dispose();
            try
            {
                if (!_process.HasExited) _process.Kill();
                File.Delete(SocketPath);
            }
            catch (Exception e) when (e is InvalidOperationException || e is IOException) { }
            _process.Dispose();
        }
    }
}
