using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RadioTray
{
    internal static class WindowTests
    {
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        private static int _failures;
        private static string _last, _folder;

        private static void Eq(string got, string want, string what)
        {
            if (got == want) return;
            _failures++;
            Console.WriteLine($"ERRORE {what}: \"{got}\" invece di \"{want}\"");
        }

        private static readonly string[] Names = { "RTL 102.5", "RDS 100% Grandi Successi", "Radio Deejay", "Radio 105", "Virgin Radio", "R101", "Radio Monte Carlo",
                                                   "Radio Kiss Kiss", "Radio Capital", "Radio m2o", "Radio 24", "Radiofreccia", "Radio Subasio" };

        private static Image Cover()
        {
            var b = new Bitmap(300, 300);
            using (var g = Graphics.FromImage(b))
            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, 300, 300), Color.FromArgb(23, 51, 79), Color.FromArgb(224, 145, 77), 45f))
            {
                g.FillRectangle(brush, 0, 0, 300, 300);
                g.FillEllipse(Brushes.Moccasin, 130, 30, 100, 100);
            }
            return b;
        }

        private static NowPlayingWindow Open(string style, bool hideTitle)
        {
            var w = new NowPlayingWindow(false, null, hideTitle, style);
            w.SetRadioStyle(style);
            if (style == null) w.ApplySkin(MonthSkin.For("classic", DateTime.Now));
            w.Previous += () => _last = "prev";
            w.Toggle += () => _last = "play";
            w.Next += () => _last = "next";
            w.Favorite += () => _last = "fav";
            w.Follow += () => _last = "follow";
            w.UpdateClicked += () => _last = "update";
            w.VolumeChanged += v => _last = "volume " + v;
            w.StationChosen += s => _last = "station " + s;
            w.SeekTo += s => _last = $"seek {s:0}";
            w.Location = new Point(20, 20);
            w.Show();
            w.SetImage(Cover());
            Application.DoEvents();
            return w;
        }

        private static void Song(NowPlayingWindow w)
        {
            w.SetSeekButtons(false);
            w.SetProgress(-1, 0);
            w.SetDial(Names, 6, true, "22:00", "24:00", 0.56);
            w.SetVersion("0.31.4", null, false);
            w.Show("Love’s Holiday", "Earth, Wind & Fire", "Radio Monte Carlo · Monte Carlo Nights Story", "MP3 128 kbps", "In riproduzione", true, true, false, 80);
            Application.DoEvents();
        }

        private static void Save(NowPlayingWindow w, int width, int height, string name)
        {
            w.ClientSize = new Size(width, height);
            for (int i = 0; i < 60; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }   // la lancetta arriva
            using (var b = new Bitmap(w.Width, w.Height, PixelFormat.Format32bppArgb))
            {
                w.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                b.Save(Path.Combine(_folder, name + ".png"), ImageFormat.Png);
            }
        }

        private static IntPtr At(Point p) => (IntPtr)((p.Y << 16) | (p.X & 0xFFFF));

        private static void Drag(RadioView v, Point a, Point b)
        {
            SendMessage(v.Handle, 0x201, (IntPtr)1, At(a));                      // giù
            if (a != b) SendMessage(v.Handle, 0x200, (IntPtr)1, At(b));          // mosso
            SendMessage(v.Handle, 0x202, IntPtr.Zero, At(b));                    // su
            Application.DoEvents();
        }

        private static string Click(RadioView v, string control)
        {
            _last = null;
            var p = v.PointFor(control);
            if (p == null) return "(assente)";
            Drag(v, p.Value, p.Value);
            return _last ?? "(niente)";
        }

        private static string Wheel(RadioView v, string control, int delta)
        {
            _last = null;
            var p = v.PointToScreen(v.PointFor(control).Value);
            SendMessage(v.Handle, 0x20A, (IntPtr)(delta << 16), At(p));
            for (int i = 0; i < 80; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
            return _last ?? "(niente)";
        }

        [STAThread]
        private static int Main(string[] args)
        {
            _folder = args.Length > 0 ? args[0] : ".";
            Directory.CreateDirectory(_folder);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Console.WriteLine("carattere stretto: " + RadioView.NarrowFont);
            double widest = RadioView.WidestLetter(false);
            Console.WriteLine($"lettera più larga: {widest:0.00} del suo spazio (con il grassetto aggiunto: {RadioView.WidestLetter(true):0.00})");
            Eq((widest > 0.5 && widest < 1).ToString(), "True", "le lettere non si accavallano");
            // il difetto si vede solo su Windows 10, non sul Windows della CI: per questo si controlla anche lo stile
            if (RadioView.NarrowFont.StartsWith("Bahnschrift")) Eq(RadioView.NarrowFontStyle.ToString(), "Regular", "niente grassetto aggiunto a Bahnschrift");

            using (var w = Open(null, false)) { Song(w); Save(w, 480, 256, "0-classica"); }

            using (var w = Open("radio-light", true))
            {
                var v = w.Controls.OfType<RadioView>().Single();
                Eq(w.ClientSize.ToString(), NowPlayingWindow.RadioClientSize.ToString(), "dimensione iniziale");
                Eq(w.Controls.Cast<Control>().Count(c => c.Visible).ToString(), "1", "si vede solo la radio");
                Song(w);
                Save(w, 600, 372, "1-chiara");
                w.SetRadioStyle("radio-dark");
                Save(w, 600, 372, "2-scura");
                Save(w, 440, 170, "3-compatta-scura");
                w.SetRadioStyle("radio-light");
                Save(w, 440, 170, "4-compatta-chiara");
                Save(w, 900, 480, "5-grande");
                w.ClientSize = new Size(602, 374);
                foreach (string key in new[] { "prev", "play", "next", "fav" }) Eq(Click(v, key), key, key);
                Eq(Click(v, "follow"), "(niente)", "nessun programma da seguire");
                Eq(Click(v, "station:Radio Kiss Kiss"), "station Radio Kiss Kiss", "scala");
                Song(w);
                Eq(Click(v, "station:Radio Monte Carlo"), "(niente)", "stazione già in ascolto");
                Eq(Click(v, "scale:0.5"), "(niente)", "programma in onda");
                _last = null;
                var k = v.PointFor("volume").Value;
                Drag(v, k, new Point(k.X, k.Y + 50));
                Eq(_last, "volume 50", "manopola del volume");
                _last = null;
                k = v.PointFor("stations").Value;
                Drag(v, k, new Point(k.X + 30, k.Y));
                Eq(_last, "station Radio Capital", "manopola delle stazioni");
                _last = null;
                Drag(v, v.PointFor("play").Value, new Point(5, 5));
                Eq(_last ?? "(niente)", "(niente)", "tasto lasciato fuori");
                Song(w);
                Eq(Wheel(v, "volume", 120), "volume 85", "rotella sul volume");
                Song(w);
                Eq(Wheel(v, "stations", 240), "station Radio Capital", "rotella sulle stazioni");
                // i bordi restano alla finestra, per ridimensionarla
                Eq(SendMessage(v.Handle, 0x84, IntPtr.Zero, At(v.PointToScreen(new Point(2, 100)))).ToInt64().ToString(), "-1", "bordo");
                Eq(SendMessage(v.Handle, 0x84, IntPtr.Zero, At(v.PointToScreen(new Point(200, 100)))).ToInt64().ToString(), "1", "interno");

                Song(w);
                w.SetDial(Names, 3, true, "7:00", "10:00", 0.7);
                w.Show("Tutto Esaurito", "con Marco Galli, Pierluigi Pardo e Giovanni Capuano · 07:00–10:00 · mancano 55 min", "Radio 105 · FM 96.1", null, "In riproduzione", true, true, false, 35, true, false);
                w.SetVersion("0.31.4", "0.32.0", false);
                Save(w, 600, 372, "6-programma-e-aggiornamento");
                Save(w, 440, 170, "6b-programma-compatta");
                w.ClientSize = new Size(602, 374);
                Eq(Click(v, "follow"), "follow", "segui");

                w.SetSeekButtons(true);
                w.SetProgress(748, 6364);
                w.Show("#801: Il tuo errore preferito, una puntata dal titolo molto lungo che non ci sta", "EasyApple", "12:28 di 1:46:04", null, "In pausa", true, true, false, 80, canFavorite: false);
                Save(w, 600, 372, "7-puntata");
                w.ClientSize = new Size(602, 374);
                Eq(Click(v, "scale:0.5"), "seek 3182", "salto nella puntata");
                w.SetProgress(748, 6364);
                Save(w, 440, 170, "8-puntata-compatta");

                Song(w);
                var rmc = new[] { "Radio Kiss Kiss", "Radio Capital", "Radio m2o", "Radio 24", "Radiofreccia", "Radio Subasio", "RMC Nights", "RMC Romantic", "RMC R&B",
                                  "RMC Love Songs", "RMC Hits", "Radio Italia Solo Musica", "RMC New Classics", "RMC Duets" };
                w.SetDial(rmc, 8, true, "", "", -1);
                w.SetRadioStyle("radio-dark");
                Save(w, 600, 372, "9-nomi-lunghi-scura");
            }
            using (var w = Open("radio-dark", true))
            {
                // come nella schermata dell'utente: "Radio m2o" accanto alla lancetta di Radio 24, e una riga piccola troppo lunga
                var v = w.Controls.OfType<RadioView>().Single();
                Song(w);
                w.SetDial(new[] { "RTL 102.5", "Virgin Radio", "R101", "Radio Monte Carlo", "Radio Kiss Kiss", "Radio Capital", "Radio m2o", "Radio 24", "Radiofreccia", "Radio Subasio",
                                  "RMC Nights", "RMC Romantic", "RMC R&B", "RMC Love Songs", "RMC Hits" }, 7, true, "19:10", "20:00", 0.48);
                w.Show("Leoni per Agnelli", "con Manuel Agnelli · 19:10–20:00 · mancano 26 min", "Radio 24 · FM 103.5 · A seguire alle 20:00: GR · Giornale Radio", "AAC 48 kbps",
                       "In riproduzione", true, true, false, 80, true, false);
                Save(w, 600, 372, "11-lancetta-e-riga-piccola");
                w.ClientSize = new Size(602, 374);
                Eq(Click(v, "station:Radio m2o"), "station Radio m2o", "nome scostato dalla lancetta");
            }
            using (var w = Open("radio-dark", false)) { Song(w); Save(w, 600, 372, "10-barra-di-windows"); }
            Console.WriteLine(_failures == 0 ? "finestra: tutto bene" : $"{_failures} errori");
            return _failures == 0 ? 0 : 1;
        }
    }
}
