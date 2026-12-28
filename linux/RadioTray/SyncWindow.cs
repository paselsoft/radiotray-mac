using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>La chiave di GitHub per la sincronizzazione. Si salva solo se GitHub l'accetta.</summary>
    internal sealed class SyncWindow : Window
    {
        private readonly TextBox _key = new TextBox { PasswordChar = '•', Watermark = "ghp_…", Width = 440, HorizontalAlignment = HorizontalAlignment.Left };
        private readonly TextBlock _status = Ui.Text("");
        private readonly Button _activate, _close;
        private readonly Func<string, Task<(bool ok, string text)>> _run;
        private bool _done;

        /// <summary>run prova la chiave e fa la prima sincronizzazione.</summary>
        public SyncWindow(WindowIcon icon, Func<string, Task<(bool ok, string text)>> run)
        {
            _run = run;
            Title = "Sincronizzazione - RadioTray";
            Icon = icon;
            CanResize = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _activate = Ui.Button("Attiva", TryKey, true);
            _close = Ui.Button("Annulla", Close);
            _key.KeyDown += (s, e) => { if (e.Key == Key.Enter) TryKey(); };
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14, Width = 480 };
            panel.Children.Add(new TextBlock { Text = "Le stesse stazioni e gli stessi brani ★ ovunque", FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(Ui.Text("Stazioni, brani preferiti, podcast e serie TV diventano uguali su Mac, Windows, Linux e sito, attraverso un Gist segreto del tuo account GitHub."));
            panel.Children.Add(Ui.Text("Incolla la chiave di GitHub che usi già sugli altri computer. Se non l'hai più, creane una di tipo \"classic\" con il solo permesso \"gist\":"));
            panel.Children.Add(Ui.Button("Crea la chiave su GitHub…", () => Ui.Open(BookmarksSync.NewTokenUrl)));
            panel.Children.Add(_key);
            panel.Children.Add(_status);
            var buttons = Ui.Row(_close, _activate);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            panel.Children.Add(buttons);
            Content = panel;
            Opened += (s, e) => _key.Focus();
        }

        private void Say(string text, bool error)
        {
            _status.Text = text;
            _status.Foreground = error ? Brushes.IndianRed : null;
            if (!error) _status.ClearValue(TextBlock.ForegroundProperty);
        }

        private async void TryKey()
        {
            if (_done) { Close(); return; }
            string key = (_key.Text ?? "").Trim();
            if (key.Length < 20 || key.Contains(' ')) { Say("Questa non sembra una chiave di GitHub: di solito comincia con ghp_.", true); return; }
            _activate.IsEnabled = _key.IsEnabled = false;
            Say("Mi collego a GitHub…", false);
            var (ok, text) = await _run(key);
            Say(text, !ok);
            _activate.IsEnabled = true;
            _key.IsEnabled = !ok;
            if (!ok) return;
            _done = true;
            _key.Text = "";
            _activate.Content = "Fatto";
            _close.IsVisible = false;
        }
    }
}
