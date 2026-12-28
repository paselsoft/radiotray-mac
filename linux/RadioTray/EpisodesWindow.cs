using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace RadioTray
{
    /// <summary>Le ultime puntate di un programma della radio: doppio clic o Ascolta.</summary>
    internal sealed class EpisodesWindow : Window
    {
        public EpisodesWindow(WindowIcon icon, string show, Func<Task<List<Episode>>> load, Func<Episode, string> label, Action<Episode> play)
        {
            Title = show + " - RadioTray";
            Icon = icon;
            Width = 560;
            Height = 330;
            MinWidth = 380;
            MinHeight = 220;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var status = Ui.Text("Cerco le ultime puntate…");
            var list = new ListBox();
            List<Episode> episodes = null;
            void Listen()
            {
                if (episodes == null || list.SelectedIndex < 0) return;
                var e = episodes[list.SelectedIndex];
                Close();
                play(e);
            }
            var listen = Ui.Button("Ascolta", Listen, true);
            listen.IsEnabled = false;
            var buttons = Ui.Row(Ui.Button("Chiudi", Close), listen);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            var panel = new DockPanel { Margin = new Thickness(16) };
            status.Margin = new Thickness(0, 0, 0, 10);
            buttons.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(status, Dock.Top);
            DockPanel.SetDock(buttons, Dock.Bottom);
            panel.Children.AddRange(new Control[] { status, buttons, list });
            Content = panel;
            list.DoubleTapped += (s, e) => Listen();
            list.KeyDown += (s, e) => { if (e.Key == Key.Enter) Listen(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Opened += async (s, e) =>
            {
                try
                {
                    var found = await Task.Run(load);
                    var labels = found.ConvertAll(x => label(x));
                    episodes = found;
                    list.ItemsSource = labels;
                    list.SelectedIndex = found.Count > 0 ? 0 : -1;
                    listen.IsEnabled = found.Count > 0;
                    status.Text = found.Count > 0 ? "Le ultime puntate di " + show : "Non ci sono puntate da riascoltare.";
                }
                catch (Exception x)
                {
                    Log.Write($"Puntate di «{show}» non scaricate: {x.GetBaseException().Message}");
                    status.Text = "Puntate non scaricate: " + x.GetBaseException().Message;
                }
            };
        }
    }
}
