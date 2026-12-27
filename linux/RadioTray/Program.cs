using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;

namespace RadioTray
{
    internal static class Program
    {
        private const string Help =
            "RadioTray: le tue radio nell'area di notifica\n\n" +
            "  radiotray                avvia l'app\n" +
            "  radiotray play-pause     accende o spegne\n" +
            "  radiotray play | stop | next | previous | volume-up | volume-down | favorite | restart-audio | quit\n" +
            "  radiotray status         che cosa suona adesso\n" +
            "  radiotray --version\n";

        private static string SocketPath => Path.Combine(Mpv.RuntimeFolder, "radiotray.sock");

        [STAThread]
        private static int Main(string[] args)
        {
            string arg = args.Length > 0 ? args[0] : null;
            if (arg == "--version") { Console.WriteLine("RadioTray " + Net.Version); return 0; }
            if (arg == "--help" || arg == "-h" || (arg != null && Array.IndexOf(TrayApp.Commands, arg) < 0)) { Console.WriteLine(Help); return arg.StartsWith("-h") || arg == "--help" ? 0 : 2; }
            string reply = Ask(arg ?? "hello");
            if (reply != null) { Console.WriteLine(reply); return 0; }
            if (arg != null) { Console.Error.WriteLine("RadioTray non è in esecuzione"); return 1; }
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) { Console.Error.WriteLine("RadioTray va avviato da una sessione grafica (X11)"); return 1; }

            AppPaths.Ensure();
            Log.Write($"--- RadioTray {Net.Version} per Linux, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}, desktop {Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")}");
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Errore imprevisto: " + e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (s, e) => { Log.Write("Errore in un'attività: " + e.Exception.GetBaseException().Message); e.SetObserved(); };
            HotKeys.InitThreads();
            using (Listen())
                return AppBuilder.Configure<TrayApp>().UsePlatformDetect()
                    // niente scheda video: nelle macchine virtuali le finestre possono restare bianche, e qui non serve velocità
                    .With(new X11PlatformOptions { RenderingMode = new[] { X11RenderingMode.Software } })
                    .StartWithClassicDesktopLifetime(Array.Empty<string>(), ShutdownMode.OnExplicitShutdown);
        }

        /// <summary>Manda un comando all'app già aperta; null se non c'è.</summary>
        private static string Ask(string command)
        {
            if (!File.Exists(SocketPath)) return null;
            try
            {
                using (var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 4000 })
                {
                    s.Connect(new UnixDomainSocketEndPoint(SocketPath));
                    s.Send(Encoding.UTF8.GetBytes(command + "\n"));
                    var buffer = new byte[4096];
                    int n = s.Receive(buffer);
                    return Encoding.UTF8.GetString(buffer, 0, n);
                }
            }
            catch (SocketException) { return null; }
        }

        private static IDisposable Listen()
        {
            string path = SocketPath;
            try { File.Delete(path); } catch (IOException) { }
            var server = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            server.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            server.Listen(4);
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    Socket client;
                    try { client = await server.AcceptAsync(); }
                    catch (Exception e) when (e is SocketException || e is ObjectDisposedException) { return; }
                    using (client)
                        try
                        {
                            var buffer = new byte[256];
                            using (var timer = new CancellationTokenSource(2000))
                            {
                                int n = await client.ReceiveAsync(buffer.AsMemory(), timer.Token);
                                string answer = await TrayApp.RunCommand(Encoding.UTF8.GetString(buffer, 0, n).Trim());
                                await client.SendAsync(Encoding.UTF8.GetBytes(answer), timer.Token);
                            }
                        }
                        catch (Exception e) when (e is SocketException || e is OperationCanceledException) { }
                }
            });
            return new Closer(() => { server.Dispose(); try { File.Delete(path); } catch (IOException) { } });
        }

        private sealed class Closer : IDisposable
        {
            private readonly Action _action;
            public Closer(Action action) { _action = action; }
            public void Dispose() => _action();
        }
    }
}
