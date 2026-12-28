using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace RadioTray
{
    /// <summary>Backup: esporta e importa lo stesso file di Mac e Windows, ed esporta le stazioni come playlist.</summary>
    internal sealed class BackupWindow : Window
    {
        private readonly TextBlock _status = Ui.Text("");

        /// <summary>make crea il backup di adesso; merge aggiunge quello che manca e restituisce il riassunto; playlist dà le stazioni in .m3u.</summary>
        public BackupWindow(WindowIcon icon, Func<Backup> make, Func<Backup, string> merge, Func<string> playlist)
        {
            Title = "Backup - RadioTray";
            Icon = icon;
            CanResize = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14, Width = 500 };
            panel.Children.AddRange(new Control[]
            {
                Ui.Text("Il backup contiene stazioni, brani preferiti, ascoltati di recente e impostazioni. È lo stesso file di RadioTray per Mac e Windows: si può passare da uno all'altro."),
                Ui.Text("La chiave di GitHub non c'è mai.", true),
                Ui.Row(Ui.Button("Esporta backup…", () => Export(make), true), Ui.Button("Importa backup…", () => Import(icon, merge))),
                Ui.Text("Per usare le stazioni in un altro programma, per esempio VLC:"),
                Ui.Row(Ui.Button("Esporta come playlist…", () => SaveText("RadioTray.m3u", "Playlist", "m3u", playlist, "Playlist salvata"))),
                _status,
            });
            Content = panel;
        }

        private void Say(string text, bool error = false)
        {
            _status.Text = text;
            if (error) _status.Foreground = Brushes.IndianRed; else _status.ClearValue(TextBlock.ForegroundProperty);
        }

        private Task<IStorageFolder> Documents() => StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Documents);

        private void Export(Func<Backup> make)
        {
            Backup b = null;
            SaveText("RadioTray-backup.json", "Backup di RadioTray", "json", () => (b = make()).ToJson(), null,
                     () => $"Backup salvato: {b.StationCount} stazioni, {b.Favorites.Tracks.Count} brani preferiti, {b.History.Tracks.Count} ascoltati di recente.");
        }

        private async void SaveText(string name, string type, string extension, Func<string> text, string done, Func<string> describe = null)
        {
            try
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = type, SuggestedStartLocation = await Documents(), SuggestedFileName = name, DefaultExtension = extension,
                    FileTypeChoices = new[] { new FilePickerFileType(type) { Patterns = new[] { "*." + extension } } },
                });
                if (file == null) return;
                string content = text();
                using (var s = await file.OpenWriteAsync())
                {
                    s.SetLength(0);
                    using (var w = new StreamWriter(s, new UTF8Encoding(false))) await w.WriteAsync(content);
                }
                Log.Write(type + " esportato in " + file.Name);
                Say((describe?.Invoke() ?? done + ".") + "\n" + (file.TryGetLocalPath() ?? file.Name));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Say("Impossibile salvare: " + e.Message, true); }
        }

        private async void Import(WindowIcon icon, Func<Backup, string> merge)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Importa backup di RadioTray", SuggestedStartLocation = await Documents(), FileTypeFilter = new[] { new FilePickerFileType("Backup di RadioTray") { Patterns = new[] { "*.json" } } },
            });
            if (files.Count == 0) return;
            try
            {
                string text;
                using (var s = await files[0].OpenReadAsync())
                using (var r = new StreamReader(s, Encoding.UTF8)) text = await r.ReadToEndAsync();
                var b = Backup.Parse(text, out string error);
                if (b == null) { Say(error, true); return; }
                string from = "RadioTray " + b.AppVersion + (b.Created.HasValue ? $" del {b.Created.Value.ToLocalTime():dd/MM/yyyy HH:mm}" : "");
                if (await Dialogs.Ask(this, icon, "Importa backup", $"Backup di {from}:\n{b.StationCount} stazioni, {b.Favorites.Tracks.Count} brani preferiti, {b.History.Tracks.Count} ascoltati di recente.\n\n" +
                                      "Si aggiunge quello che manca; quello che hai già resta com'è.", "Importa", "Annulla") != 0) return;
                Say(merge(b));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Say("Impossibile leggere il file: " + e.Message, true); }
        }
    }
}
