using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>Le domande brevi: scelta tra pulsanti e piccoli moduli con uno o più campi.</summary>
    internal sealed class Dialogs : Window
    {
        public sealed class Field
        {
            public string Label, Value = "";
            public string[] Choices;   // se ci sono: si sceglie o si scrive un valore nuovo
        }

        private int _answer = -1;

        private Dialogs(string title, WindowIcon icon)
        {
            Title = title;
            Icon = icon;
            CanResize = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }

        private Task Run(Window owner)
        {
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) return ShowDialog(owner);
            var done = new TaskCompletionSource();
            Closed += (s, e) => done.TrySetResult();
            Show();
            Activate();
            return done.Task;
        }

        private static StackPanel Panel(params Control[] items)
        {
            var p = new StackPanel { Margin = new Thickness(20), Spacing = 12, Width = 440 };
            p.Children.AddRange(items);
            return p;
        }

        /// <summary>L'indice del pulsante premuto (il primo è quello consigliato), -1 se si chiude la finestra.</summary>
        public static async Task<int> Ask(Window owner, WindowIcon icon, string title, string text, params string[] buttons)
        {
            var d = new Dialogs(title, icon);
            var row = Ui.Row(buttons.Select((b, i) => (Control)Ui.Button(b, () => { d._answer = i; d.Close(); }, i == 0)).Reverse().ToArray());
            row.HorizontalAlignment = HorizontalAlignment.Right;
            d.Content = Panel(Ui.Text(text), row);
            d.Opened += (s, e) => row.Children[row.Children.Count - 1].Focus();
            await d.Run(owner);
            return d._answer;
        }

        /// <summary>Un modulo: resta aperto finché accept restituisce un errore (da mostrare); vero se accettato.</summary>
        public static async Task<bool> Form(Window owner, WindowIcon icon, string title, string ok, IReadOnlyList<Field> fields, Func<string[], string> accept)
        {
            var d = new Dialogs(title, icon);
            var panel = Panel();
            var read = new List<Func<string>>();
            Control first = null;
            foreach (var f in fields)
            {
                Control input;
                if (f.Choices != null)
                {
                    var c = new ComboBox { IsEditable = true, ItemsSource = f.Choices, HorizontalAlignment = HorizontalAlignment.Stretch };
                    c.SelectedItem = f.Choices.Contains(f.Value) ? f.Value : null;
                    c.Text = f.Value;
                    read.Add(() => (c.Text ?? "").Trim());
                    input = c;
                }
                else
                {
                    var t = new TextBox { Text = f.Value };
                    read.Add(() => (t.Text ?? "").Trim());
                    input = t;
                    if (first == null) d.Opened += (s, e) => { t.Focus(); t.SelectAll(); };
                }
                first ??= input;
                panel.Children.Add(new StackPanel { Spacing = 4, Children = { Ui.Text(f.Label), input } });
            }
            var error = Ui.Text("");
            error.Foreground = Brushes.IndianRed;
            error.IsVisible = false;
            void Accept()
            {
                string problem = accept(read.Select(r => r()).ToArray());
                if (problem == null) { d._answer = 0; d.Close(); return; }
                error.Text = problem;
                error.IsVisible = true;
            }
            var row = Ui.Row(Ui.Button("Annulla", d.Close), Ui.Button(ok, Accept, true));
            row.HorizontalAlignment = HorizontalAlignment.Right;
            panel.Children.Add(error);
            panel.Children.Add(row);
            d.Content = panel;
            d.KeyDown += (s, e) => { if (e.Key == Key.Enter) { Accept(); e.Handled = true; } };
            await d.Run(owner);
            return d._answer == 0;
        }
    }
}
