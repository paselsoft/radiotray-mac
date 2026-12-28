using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>Radiosveglia: ora, giorni, stazione, volume crescente. Scrive nelle impostazioni solo con Salva.</summary>
    internal sealed class AlarmWindow : Window
    {
        private static NumericUpDown Number(int value, int max) => new NumericUpDown { Minimum = 0, Maximum = max, Value = value, FormatString = "00", Width = 110, ParsingNumberStyle = System.Globalization.NumberStyles.Integer };

        public AlarmWindow(WindowIcon icon, Settings s, IReadOnlyList<(string group, string station)> stations, string group, string station, Action saved)
        {
            Title = "Radiosveglia - RadioTray";
            Icon = icon;
            CanResize = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var on = new CheckBox { Content = "Sveglia attiva", IsChecked = s.AlarmEnabled || s.AlarmStation == null };
            NumericUpDown hour = Number(s.AlarmMinutes / 60, 23), minute = Number(s.AlarmMinutes % 60, 59);
            var days = new[] { "Lu", "Ma", "Me", "Gi", "Ve", "Sa", "Do" }.Select((n, i) => new CheckBox { Content = n, MinWidth = 58, IsChecked = (s.AlarmDays & (1 << i)) != 0 }).ToArray();
            var list = new ComboBox { Width = 420, ItemsSource = stations.Select(x => x.group == Bookmarks.RootGroupName ? x.station : $"{x.station}  ({x.group})").ToArray() };
            string g = s.AlarmGroup ?? group, n0 = s.AlarmStation ?? station;
            list.SelectedIndex = Math.Max(0, stations.ToList().FindIndex(x => x.group == g && x.station == n0));
            var fade = new CheckBox { Content = "Volume crescente: arriva a quello abituale in 2 minuti", IsChecked = s.AlarmFadeIn };
            var status = Ui.Text("");
            status.Foreground = Brushes.IndianRed;
            status.IsVisible = false;

            void Save()
            {
                int mask = 0;
                for (int i = 0; i < 7; i++) if (days[i].IsChecked == true) mask |= 1 << i;
                bool active = on.IsChecked == true;
                if (active && mask == 0) { status.Text = "Scegli almeno un giorno."; status.IsVisible = true; return; }
                s.AlarmEnabled = active;
                s.AlarmMinutes = (int)(hour.Value ?? 0) * 60 + (int)(minute.Value ?? 0);
                s.AlarmDays = mask;
                (s.AlarmGroup, s.AlarmStation) = stations[list.SelectedIndex];
                s.AlarmFadeIn = fade.IsChecked == true;
                // se l'ora scelta è appena passata, oggi non suona più
                s.AlarmLastFired = active && Alarm.ShouldFire(DateTime.Now, s.AlarmMinutes, s.AlarmDays, null) ? TrayApp.DayText(DateTime.Now) : null;
                s.Save();
                Close();
                saved();
            }

            var buttons = Ui.Row(Ui.Button("Annulla", Close), Ui.Button("Salva", Save, true));
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14, Width = 460 };
            panel.Children.AddRange(new Control[]
            {
                on, Ui.Row(Ui.Text("Ora"), hour, Ui.Text(":"), minute), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 },
                Ui.Text("Stazione"), list, fade,
                Ui.Text("Il computer deve essere acceso, con RadioTray aperta. Se si risveglia entro 10 minuti dall'ora, la sveglia suona lo stesso.", true), status, buttons,
            });
            ((StackPanel)panel.Children[2]).Children.AddRange(days);
            Content = panel;
            KeyDown += (o, e) => { if (e.Key == Key.Escape) Close(); };
        }
    }
}
