using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace RadioTray
{
    /// <summary>
    /// Disegna la finestra In riproduzione in vari stati, senza schermo, e prova i comandi: gli stessi casi di Mac (make window) e
    /// Windows (RadioTray.WindowTests). Uso: Prove finestra cartella
    /// </summary>
    internal static class WindowTests
    {
        private sealed class ProvaApp : Application { public override void Initialize() => Styles.Add(new FluentTheme()); }

        private static int _failures;
        private static string _last, _folder;
        private static NowPlayingWindow _w;

        private static void Eq(object got, object want, string what)
        {
            if (Equals(got, want)) return;
            _failures++;
            Console.WriteLine($"ERRORE {what}: \"{got}\" invece di \"{want}\"");
        }

        private static readonly string[] Names = { "RTL 102.5", "RDS 100% Grandi Successi", "Radio Deejay", "Radio 105", "Virgin Radio", "R101", "Radio Monte Carlo",
                                                   "Radio Kiss Kiss", "Radio Capital", "Radio m2o", "Radio 24", "Radiofreccia", "Radio Subasio" };

        private static void Wait(int ms = 0)
        {
            Dispatcher.UIThread.RunJobs();
            if (ms > 0) using (var end = new CancellationTokenSource(ms)) Dispatcher.UIThread.MainLoop(end.Token);   // così vanno anche i timer
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        private static void Song()
        {
            var r = _w.Radio;
            r.SeekMode = false;
            r.Stations = Names; r.Current = 6;
            r.ScaleStart = "22:00"; r.ScaleEnd = "24:00"; r.ScaleAt = 0.56; r.ScaleSeconds = 0;
            r.Title = "Love’s Holiday"; r.Artist = "Earth, Wind & Fire"; r.Station = "Radio Monte Carlo · Monte Carlo Nights Story · MP3 128 kbps";
            r.Active = true; r.CanFavorite = true; r.Favorite = false; r.Follow = null; r.Volume = 80; r.Version = "0.4.0";
            r.Reload();
            Wait();
        }

        private static void Save(int width, int height, string name)
        {
            _w.Width = width; _w.Height = height;
            Wait(700);   // la lancetta arriva
            using (var frame = _w.CaptureRenderedFrame()) frame.Save(Path.Combine(_folder, name + ".png"));
        }

        private static string Click(string control)
        {
            _last = null;
            if (!(_w.Radio.PointFor(control) is Point p)) return "(assente)";
            _w.MouseDown(p, MouseButton.Left);
            _w.MouseUp(p, MouseButton.Left);
            Wait();
            return _last ?? "(niente)";
        }

        private static string Drag(string control, double dx, double dy)
        {
            _last = null;
            var p = _w.Radio.PointFor(control).Value;
            _w.MouseDown(p, MouseButton.Left);
            _w.MouseMove(new Point(p.X + dx, p.Y + dy));
            _w.MouseUp(new Point(p.X + dx, p.Y + dy), MouseButton.Left);
            Wait();
            return _last ?? "(niente)";
        }

        private static string Wheel(string control, int notches)
        {
            _last = null;
            _w.MouseWheel(_w.Radio.PointFor(control).Value, new Vector(0, notches));
            Wait(700);
            return _last ?? "(niente)";
        }

        private static string Press(Key key) { _last = null; _w.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null); Wait(); return _last ?? "(niente)"; }

        private static Bitmap Cover()
        {
            var b = new RenderTargetBitmap(new PixelSize(300, 300));
            using (var g = b.CreateDrawingContext())
            {
                g.FillRectangle(new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb(120, 98, 78)), new Rect(0, 0, 300, 300));
                g.DrawEllipse(Avalonia.Media.Brushes.Moccasin, null, new Point(180, 80), 50, 50);
            }
            return b;
        }

        public static int Run(string folder)
        {
            _folder = folder;
            Directory.CreateDirectory(folder);
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Directory.CreateTempSubdirectory("radiotray-finestra").FullName);
            AppBuilder.Configure<ProvaApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();

            var settings = new Settings { Skin = "radio-light" };
            _w = new NowPlayingWindow(null, settings);
            var r = _w.Radio;
            r.Artwork = Cover();
            r.Pressed += k => _last = k;
            r.VolumeChanged += v => _last = "volume " + v;
            r.StationChosen += s => _last = "station " + s;
            r.SeekTo += s => _last = $"seek {s:0}";
            _w.Show();
            Wait();
            Eq($"{_w.ClientSize.Width}×{_w.ClientSize.Height}", "600×372", "dimensione iniziale");
            Song();
            Save(600, 372, "1-chiara");
            void Dark(bool on) { r.Dark = on; r.Reload(); }
            Dark(true);
            Save(600, 372, "2-scura");
            Save(440, 170, "3-compatta-scura");
            Dark(false);
            Save(440, 170, "4-compatta-chiara");
            Eq(Click("station:R101"), "station R101", "compatta: scala");
            Eq(Click("follow"), "(assente)", "compatta: senza Segui");
            Save(900, 480, "5-grande");
            Save(600, 372, "1b-di-nuovo");

            foreach (string key in new[] { "prev", "play", "next", "fav" }) Eq(Click(key), key, key);
            Eq(Click("follow"), "(niente)", "nessun programma da seguire");
            Eq(Click("station:Radio Kiss Kiss"), "station Radio Kiss Kiss", "scala");
            Song();
            Eq(Click("station:Radio Monte Carlo"), "(niente)", "stazione già in ascolto");
            Eq(Click("scale:0.5"), "(niente)", "programma in onda");
            Eq(Drag("volume", 0, 50), "volume 50", "manopola del volume");
            Eq(Drag("stations", 30, 0), "station Radio Capital", "manopola delle stazioni");
            Song();
            Eq(Drag("play", 0, -150), "(niente)", "tasto lasciato fuori");
            Eq(Wheel("volume", 1), "volume 85", "rotella sul volume");
            Song();
            Eq(Wheel("stations", 2), "station Radio Capital", "rotella sulle stazioni");
            Song();
            r.Focus();
            Eq(Press(Key.Space), "play", "spazio");
            Eq(Press(Key.Right), "next", "freccia a destra");
            Eq(Press(Key.Up), "volume 85", "freccia in su");

            Song();
            r.Current = 3; r.Title = "Tutto Esaurito"; r.Artist = "con Marco Galli, Pierluigi Pardo e Giovanni Capuano · 07:00–10:00 · mancano 55 min"; r.Station = "Radio 105 · FM 96.1";
            r.CanFavorite = false; r.Follow = true; r.ScaleStart = "7:00"; r.ScaleEnd = "10:00"; r.ScaleAt = 0.7; r.Volume = 35;
            r.Reload();
            Save(600, 372, "6-programma");
            Eq(Click("follow"), "follow", "segui");
            Eq(Click("fav"), "(niente)", "★ non per i programmi");

            Song();
            r.SeekMode = true; r.Current = -1; r.Title = "#801: Il tuo errore preferito, una puntata dal titolo molto lungo che non ci sta"; r.Artist = "EasyApple"; r.Station = "12:28 di 1:46:04";
            r.ScaleStart = "12:28"; r.ScaleEnd = "1:46:04"; r.ScaleAt = 748.0 / 6364; r.ScaleSeconds = 6364; r.CanFavorite = false;
            r.Reload();
            Save(600, 372, "7-puntata");
            Eq(Click("scale:0.5"), "seek 3182", "salto nella puntata");
            Save(440, 170, "8-puntata-compatta");

            Song();
            Dark(true);
            r.Stations = new[] { "RTL 102.5", "Virgin Radio", "R101", "Radio Monte Carlo", "Radio Kiss Kiss", "Radio Capital", "Radio m2o", "Radio 24", "Radiofreccia", "Radio Subasio",
                                 "RMC Nights", "RMC Romantic", "RMC R&B", "RMC Love Songs", "RMC Hits" };
            r.Current = 7; r.Title = "Leoni per Agnelli"; r.Artist = "con Manuel Agnelli · 19:10–20:00 · mancano 26 min";
            r.Station = "Radio 24 · FM 103.5 · A seguire alle 20:00: GR · Giornale Radio · AAC 48 kbps"; r.ScaleStart = "19:10"; r.ScaleEnd = "20:00"; r.ScaleAt = 0.48;
            r.Reload();
            Save(600, 372, "9-lancetta-e-riga-piccola");
            Eq(Click("station:Radio m2o"), "station Radio m2o", "nome scostato dalla lancetta");
            // aspetto classico: skin del mese, colori del desktop, forme piccole
            void Look(string value) { settings.Skin = value; _w.ApplyOptions(); Wait(); }
            string ClickClassic(string control)
            {
                _last = null;
                if (!(_w.Classic.PointFor(control) is Point p)) return "(assente)";
                _w.MouseDown(p, MouseButton.Left);
                _w.MouseUp(p, MouseButton.Left);
                Wait();
                return _last ?? "(niente)";
            }
            Song();
            Look("5");
            Eq($"{_w.ClientSize.Width}×{_w.ClientSize.Height}", "480×280", "classica: dimensione");
            Eq(_w.IsRadio.ToString(), "False", "classica: non è la radio");
            Save(480, 256, "10-classica-maggio");
            foreach (string key in new[] { "prev", "play", "next", "fav" }) Eq(ClickClassic(key), key, "classica: " + key);
            Eq(ClickClassic("follow"), "(assente)", "classica: niente da seguire");
            Eq(ClickClassic("volume")?.StartsWith("volume "), true, "classica: volume");
            Song();
            Look("12");
            r.Follow = true; r.Favorite = true; r.Reload();
            Save(480, 256, "11-classica-dicembre");
            Eq(ClickClassic("follow"), "follow", "classica: segui");
            Eq(ClickClassic("fav"), "(niente)", "classica: ★ già nei preferiti");
            Song();
            // le caselle: clic, impostazioni e posto quando la finestra cambia forma
            void Toggle(string box) { var at = _w.Classic.PointFor(box); if (at is Point p) { _w.MouseDown(p, MouseButton.Left); _w.MouseUp(p, MouseButton.Left); Wait(); } }
            Toggle("ontop");
            Eq(settings.NowPlayingOnTop, true, "casella Sempre in primo piano");
            Eq(_w.Topmost, true, "in primo piano davvero");
            Toggle("ontop");
            Eq(settings.NowPlayingOnTop, false, "casella Sempre in primo piano tolta");
            Toggle("atlaunch");
            Eq(settings.NowPlayingAtLaunch, true, "casella Apri all'avvio");
            Save(480, 280, "20-classica-caselle");
            Save(630, 255, "21-classica-larga");
            Save(760, 300, "22-classica-una-riga");
            Look("5");
            Save(480, 280, "23-classica-caselle-maggio");
            Save(480, 210, "24-classica-bassa");
            Eq(_w.Classic.PointFor("ontop") == null, true, "finestra bassa: niente caselle");
            Look("classic");
            Save(480, 256, "12-classica-desktop");
            Save(300, 130, "13-classica-piccola");
            Look("radio-light");
            Eq($"{_w.ClientSize.Width}×{_w.ClientSize.Height}", "600×372", "ritorno alla radio: la sua dimensione");
            Eq($"{settings.NowPlayingBounds?.Width}×{settings.NowPlayingBounds?.Height}", "300×130", "dimensione classica ricordata");
            Save(600, 372, "14-di-nuovo-radio");
            // nuova versione: al posto del numero c'è il comando per aggiornare
            Song();
            Eq(Click("update"), "(niente)", "radio: nessun aggiornamento");
            r.UpdateTitle = "Aggiorna a 0.9.1"; r.Reload();
            Save(600, 372, "15-radio-aggiorna");
            Eq(Click("update"), "update", "radio: aggiorna");
            Look("5");
            Save(480, 256, "16-classica-aggiorna");
            r.UpdateTitle = "";
            Look("radio-light");
            // una puntata: barra e salti, nei due aspetti
            double sought = -1;
            r.SeekTo += s => sought = s;
            void Podcast()
            {
                Song();
                r.SeekMode = true; r.Follow = null; r.CanFavorite = false;
                r.Title = "La notte più lunga: come nasce una radio"; r.Artist = "Tecnica Arcana · 4 dic"; r.Station = "12:34 / 1:35:29 · MP3 128 kbps";
                r.ScaleStart = "12:34"; r.ScaleEnd = "1:35:29"; r.ScaleSeconds = 5729; r.ScaleAt = 754.0 / 5729;
                r.Reload();
            }
            Podcast();
            Save(600, 372, "17-radio-puntata");
            Eq(Click("next"), "next", "puntata: avanti");
            Click("scale:0.5");
            Eq(Math.Abs(sought - 2864.5) < 30, true, "puntata: clic sulla barra della radio");
            Podcast();
            Save(440, 170, "18-radio-piccola-puntata");
            Look("12");
            Podcast();
            Save(480, 256, "19-classica-puntata");
            sought = -1;
            ClickClassic("bar");
            Eq(Math.Abs(sought - 2864.5) < 60, true, "puntata: clic sulla barra classica");
            Eq(ClickClassic("prev"), "prev", "puntata: indietro");
            r.SeekMode = false; r.ScaleSeconds = 0; r.ScaleAt = -1;
            Song();
            Eq(_w.Classic.PointFor("bar") == null, true, "senza puntata niente barra");
            Look("radio-light");
            Console.WriteLine(_failures == 0 ? "finestra: tutto bene" : $"{_failures} errori");
            return _failures == 0 ? 0 : 1;
        }
    }
}
