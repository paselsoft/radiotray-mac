using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadioTray
{
    /// <summary>
    /// Nuova versione: l'app scarica il pacchetto giusto e ne controlla l'impronta, poi dà il comando per installarlo. L'installazione
    /// la fa l'utente dal terminale, perché serve la sua password.
    /// </summary>
    internal sealed class UpdateWindow : Window
    {
        /// <summary>Il tipo di pacchetto di questa distribuzione.</summary>
        public static string Extension => File.Exists("/usr/bin/pacman") ? "pkg.tar.zst" : "deb";

        private readonly TextBlock _status = Ui.Text("");
        private readonly TextBox _command = new TextBox { IsReadOnly = true, IsVisible = false, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("monospace") };
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Button _go, _copy;

        public UpdateWindow(WindowIcon icon, UpdateCheck.Release release)
        {
            Title = "Nuova versione - RadioTray";
            Icon = icon;
            CanResize = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Closed += (s, e) => _cts.Cancel();
            _go = Ui.Button("Scarica", () => Download(release), true);
            _copy = Ui.Button("Copia il comando", Copy, true);
            _copy.IsVisible = false;
            var buttons = Ui.Row(Ui.Button("Che cosa cambia…", () => Ui.Open(release.PageUrl)), Ui.Button("Chiudi", Close), _go, _copy);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14, Width = 520 };
            panel.Children.AddRange(new Control[]
            {
                new TextBlock { Text = $"È disponibile RadioTray {release.WindowsVersion}", FontSize = 18, FontWeight = FontWeight.SemiBold },
                Ui.Text($"Hai la {Net.Version}. Stazioni, brani e impostazioni restano come sono."), _status, _command, buttons,
            });
            Content = panel;
        }

        private async void Copy()
        {
            if (Clipboard == null) return;
            await Clipboard.SetTextAsync(_command.Text);
            _status.Text = "Comando copiato: incollalo nel terminale (Ctrl+Maiusc+V) e premi Invio. Alla fine chiudi e riapri RadioTray.";
        }

        private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadioTray");

        /// <summary>Toglie i pacchetti scaricati da questa app: già installati o superati.</summary>
        public static void Clean()
        {
            try { if (Directory.Exists(Folder)) foreach (string old in Directory.GetFiles(Folder, "RadioTray-Linux-*")) File.Delete(old); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Log.Write("Pacchetto non eliminato: " + e.Message); }
        }

        /// <summary>Scarica il pacchetto nella cartella dell'app, se l'impronta è quella indicata da GitHub; restituisce il percorso.</summary>
        public static async Task<string> Fetch(UpdateCheck.Release release, Action<int> progress, CancellationToken ct)
        {
            Directory.CreateDirectory(Folder);
            Clean();
            using (var r = await Net.GetHeadersAsync(new Uri(release.DownloadUrl), false, TimeSpan.FromSeconds(20), ct).ConfigureAwait(false))
            {
                if (!r.IsSuccessStatusCode) throw new NetException($"GitHub risponde HTTP {(int)r.StatusCode}");
                var data = new MemoryStream();
                var buffer = new byte[81920];
                using (var s = await r.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                {
                    int n;
                    while ((n = await s.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                    {
                        data.Write(buffer, 0, n);
                        if (data.Length > 300_000_000) throw new NetException("il file è troppo grande");
                        if (release.Size > 0) progress((int)(data.Length * 100 / release.Size));
                    }
                }
                var bytes = data.ToArray();
                string problem = UpdateCheck.Verify(bytes, release);
                if (problem != null) throw new NetException(problem);
                string path = Path.Combine(Folder, release.FileName);
                await File.WriteAllBytesAsync(path, bytes, ct).ConfigureAwait(false);
                return path;
            }
        }

        private async void Download(UpdateCheck.Release release)
        {
            _go.IsEnabled = false;
            _status.Text = "Scarico…";
            try
            {
                var report = new Progress<int>(p => { if (!_command.IsVisible) _status.Text = $"Scarico… {p}%"; });
                string path = await Task.Run(() => Fetch(release, ((IProgress<int>)report).Report, _cts.Token));
                Log.Write("Scaricato " + release.FileName + ", impronta corretta");
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string shown = path.StartsWith(home + "/") && !path.Contains(' ') ? "~" + path.Substring(home.Length) : "'" + path + "'";
                _command.Text = (Extension == "deb" ? "sudo apt install " : "sudo pacman -U ") + shown;
                _command.IsVisible = _copy.IsVisible = true;
                _go.IsVisible = false;
                _status.Text = "Scaricato e controllato. Per installarlo serve la tua password: copia questo comando e incollalo nel terminale.";
            }
            catch (OperationCanceledException) { }
            catch (Exception e) when (e is NetException || e is IOException || e is HttpRequestException || e is UnauthorizedAccessException)
            {
                Log.Write("Aggiornamento non scaricato: " + e.Message);
                _status.Text = "Non riuscito: " + e.Message;
                _go.IsEnabled = true;
            }
        }
    }
}
