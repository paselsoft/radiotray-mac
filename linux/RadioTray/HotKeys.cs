using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace RadioTray
{
    /// <summary>
    /// Scorciatoie valide in qualsiasi programma, con X11. In XFCE Ctrl+Alt con le frecce cambia l'area di lavoro e Ctrl+Alt+F
    /// apre i file: per questo i tasti sono in parte diversi da Mac e Windows. Un tasto già preso da un altro programma si salta.
    /// </summary>
    internal sealed class HotKeys : IDisposable
    {
        private const uint ShiftMask = 1, LockMask = 2, ControlMask = 4, Mod1Mask = 8, Mod2Mask = 16;
        private const uint CtrlAlt = ControlMask | Mod1Mask;

        public static readonly (string command, uint mods, uint[] keysyms, string text)[] All =
        {
            ("play-pause", CtrlAlt, new uint[] { 'p' }, "Ctrl+Alt+P   Accendi / spegni"),
            ("favorite", CtrlAlt, new uint[] { 'b' }, "Ctrl+Alt+B   Aggiungi ai brani preferiti"),
            ("next", CtrlAlt, new uint[] { 0xff56 }, "Ctrl+Alt+Pag↓   Stazione successiva"),
            ("previous", CtrlAlt, new uint[] { 0xff55 }, "Ctrl+Alt+Pag↑   Stazione precedente"),
            ("volume-up", CtrlAlt, new uint[] { '+', 0xffab }, "Ctrl+Alt++   Volume +5"),
            ("volume-down", CtrlAlt, new uint[] { '-', 0xffad }, "Ctrl+Alt+−   Volume −5"),
            ("play-pause", 0, new uint[] { 0x1008ff14 }, "Tasto ⏯   Accendi / spegni"),
            ("next", 0, new uint[] { 0x1008ff17 }, "Tasto ⏭   Stazione successiva"),
            ("previous", 0, new uint[] { 0x1008ff16 }, "Tasto ⏮   Stazione precedente"),
            ("stop", 0, new uint[] { 0x1008ff15 }, "Tasto ⏹   Spegni"),
        };

        [DllImport("libX11.so.6")] private static extern int XInitThreads();
        [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(string name);
        [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr d);
        [DllImport("libX11.so.6")] private static extern IntPtr XDefaultRootWindow(IntPtr d);
        [DllImport("libX11.so.6")] private static extern byte XKeysymToKeycode(IntPtr d, nuint keysym);
        [DllImport("libX11.so.6")] private static extern int XGrabKey(IntPtr d, int code, uint mods, IntPtr window, int owner, int pointer, int keyboard);
        [DllImport("libX11.so.6")] private static extern int XSync(IntPtr d, int discard);
        [DllImport("libX11.so.6")] private static extern int XPending(IntPtr d);
        [DllImport("libX11.so.6")] private static extern int XNextEvent(IntPtr d, IntPtr e);
        [DllImport("libX11.so.6")] private static extern int XConnectionNumber(IntPtr d);
        [DllImport("libX11.so.6")] private static extern IntPtr XSetErrorHandler(IntPtr handler);
        [DllImport("libc")] private static extern int poll(ref PollFd fds, nuint count, int timeout);

        [StructLayout(LayoutKind.Sequential)] private struct PollFd { public int fd; public short events; public short revents; }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ErrorHandler(IntPtr display, IntPtr error);
        private static int _errors;
        private static readonly ErrorHandler CountErrors = (d, e) => { Interlocked.Increment(ref _errors); return 0; };   // tenuto vivo: lo chiama X11

        /// <summary>Da chiamare prima di qualsiasi altra cosa che usi X11.</summary>
        public static void InitThreads() { try { XInitThreads(); } catch (DllNotFoundException) { } }

        private readonly SynchronizationContext _ui;
        private readonly Action<string> _pressed;
        private readonly Dictionary<int, List<(uint mods, string command)>> _keys = new Dictionary<int, List<(uint, string)>>();
        private readonly Thread _thread;
        private volatile bool _stop;

        /// <summary>Scorciatoie che altri programmi usano già.</summary>
        public readonly List<string> Failed = new List<string>();

        private HotKeys(SynchronizationContext ui, Action<string> pressed, IntPtr display)
        {
            _ui = ui;
            _pressed = pressed;
            Grab(display);
            _thread = new Thread(() => Loop(display)) { IsBackground = true, Name = "Scorciatoie" };
            _thread.Start();
        }

        /// <summary>Le scorciatoie attive, null se non c'è X11 (per esempio con Wayland).</summary>
        public static HotKeys Start(SynchronizationContext ui, Action<string> pressed)
        {
            // con Wayland X11 c'è (XWayland) ma non riceve i tasti premuti negli altri programmi
            if (Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") == "wayland") return null;
            IntPtr display;
            try { display = XOpenDisplay(null); } catch (DllNotFoundException) { return null; }
            return display == IntPtr.Zero ? null : new HotKeys(ui, pressed, display);
        }

        private void Grab(IntPtr display)
        {
            IntPtr root = XDefaultRootWindow(display);
            XSync(display, 0);
            IntPtr previous = XSetErrorHandler(Marshal.GetFunctionPointerForDelegate(CountErrors));
            try
            {
                foreach (var (command, mods, keysyms, text) in All)
                {
                    bool any = false;
                    foreach (int code in keysyms.Select(k => (int)XKeysymToKeycode(display, k)).Where(c => c != 0).Distinct())
                    {
                        _errors = 0;
                        // BlocMaiusc e BlocNum contano come modificatori: la scorciatoia deve valere anche con quelli accesi
                        // (e sulle tastiere dove "+" vuole Maiusc, anche con quello)
                        foreach (uint shift in keysyms[0] == '+' ? new[] { 0u, ShiftMask } : new[] { 0u })
                            foreach (uint extra in new[] { 0u, LockMask, Mod2Mask, LockMask | Mod2Mask })
                                XGrabKey(display, code, mods | shift | extra, root, 0, 1, 1);
                        XSync(display, 0);
                        if (_errors > 0) continue;
                        any = true;
                        if (!_keys.TryGetValue(code, out var list)) _keys[code] = list = new List<(uint, string)>();
                        list.Add((mods, command));
                        if (keysyms[0] == '+') list.Add((mods | ShiftMask, command));
                    }
                    if (!any) Failed.Add(text);
                }
            }
            finally { XSetErrorHandler(previous); }
        }

        private void Loop(IntPtr display)
        {
            IntPtr e = Marshal.AllocHGlobal(192);   // XEvent: 24 long
            var last = new Dictionary<string, long>();
            var fd = new PollFd { fd = XConnectionNumber(display), events = 1 };
            while (!_stop)
            {
                if (XPending(display) == 0) { poll(ref fd, 1, 300); continue; }
                XNextEvent(display, e);
                if (Marshal.ReadInt32(e) != 2) continue;   // KeyPress
                uint state = (uint)Marshal.ReadInt32(e, 80) & (1 | ControlMask | Mod1Mask | 64);   // Maiusc, Ctrl, Alt, Super
                int code = Marshal.ReadInt32(e, 84);
                if (!_keys.TryGetValue(code, out var list)) continue;
                string command = list.FirstOrDefault(k => k.mods == state).command;
                if (command == null) continue;
                // tasto tenuto premuto: solo il volume si ripete
                long now = Environment.TickCount64, before = last.TryGetValue(command, out long t) ? t : 0;
                last[command] = now;
                if (!command.StartsWith("volume") && now - before < 300) continue;
                _ui.Post(_ => { if (!_stop) _pressed(command); }, null);
            }
            Marshal.FreeHGlobal(e);
            XCloseDisplay(display);   // lascia liberi i tasti
        }

        public void Dispose()
        {
            _stop = true;
            _thread.Join(1000);
        }
    }
}
