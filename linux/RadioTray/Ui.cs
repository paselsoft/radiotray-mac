using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>Piccoli aiuti comuni a menu e finestre.</summary>
    internal static class Ui
    {
        public static void WriteText(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            File.Move(tmp, path, true);
        }

        /// <summary>Apre un indirizzo, un file o una cartella con il programma del desktop; falso se non si può.</summary>
        public static bool Open(string target)
        {
            try { Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { target }, UseShellExecute = false })?.Dispose(); return true; }
            catch (Win32Exception) { Log.Write("xdg-open non trovato"); return false; }
        }

        /// <summary>Scrive nel registro quando una finestra si chiude e per ordine di chi: l'app, il desktop, o un tasto premuto poco prima.</summary>
        public static void LogClosing(Window w)
        {
            string name = w.GetType().Name, key = "nessuno";
            long at = 0;
            w.AddHandler(InputElement.KeyDownEvent, (s, e) => { key = e.Key.ToString().Length == 1 ? "lettera" : e.Key.ToString(); at = Environment.TickCount64; }, RoutingStrategies.Tunnel);
            w.Opened += (s, e) => Log.Write("Finestra aperta: " + name);
            w.Closing += (s, e) => Log.Write($"Finestra in chiusura: {name}, {(e.IsProgrammatic ? "chiesta dall'app" : "chiesta dal desktop")} ({e.CloseReason}), ultimo tasto: {key}" +
                                             (at > 0 ? $" {(Environment.TickCount64 - at) / 1000.0:0.0} s prima" : ""));
        }

        public static Button Button(string text, Action click, bool main = false)
        {
            var b = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
            if (main) b.Classes.Add("accent");
            b.Click += (s, e) => click();
            return b;
        }

        public static TextBlock Text(string text, bool soft = false) => new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Opacity = soft ? 0.7 : 1,
        };

        /// <summary>Una finestra con i comandi in alto, il contenuto in mezzo, lo stato e i pulsanti in basso.</summary>
        public static Control Framed(Control top, Control middle, Control status, Control buttons)
        {
            top.Margin = new Thickness(12);
            var bottom = new DockPanel { Margin = new Thickness(12) };
            DockPanel.SetDock(buttons, Dock.Right);
            status.Margin = new Thickness(0, 0, 12, 0);
            bottom.Children.Add(buttons);
            bottom.Children.Add(status);
            var all = new DockPanel();
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            all.Children.Add(top);
            all.Children.Add(bottom);
            all.Children.Add(middle);
            return all;
        }

        public static StackPanel Row(params Control[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            p.Children.AddRange(items);
            return p;
        }
    }

    /// <summary>Avvio con il desktop: un file in ~/.config/autostart, letto da XFCE e dagli altri desktop.</summary>
    internal static class Startup
    {
        private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "radiotray.desktop");

        public static bool IsEnabled
        {
            // i pannelli di configurazione non cancellano il file: ci scrivono Hidden=true
            get { try { return File.Exists(FilePath) && !File.ReadAllText(FilePath).Contains("Hidden=true"); } catch (IOException) { return false; } }
        }

        public static void Set(bool on)
        {
            try
            {
                if (!on) { File.Delete(FilePath); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string command = File.Exists("/usr/bin/radiotray") ? "radiotray" : "\"" + Environment.ProcessPath + "\"";
                Ui.WriteText(FilePath, $"[Desktop Entry]\nType=Application\nName=RadioTray\nComment=Le tue radio nell'area di notifica\nExec={command}\nIcon=radiotray\nTerminal=false\n");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Avvio automatico non modificato: " + e.Message); }
        }
    }
}
