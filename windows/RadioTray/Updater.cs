using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RadioTray
{
    /// <summary>
    /// Installa una nuova versione da GitHub: scarica lo .zip, ne controlla dimensione e impronta SHA-256,
    /// sostituisce i file del programma (quelli in uso si rinominano in .old, Windows lo permette) e riavvia.
    /// Se qualcosa va storto rimette i file di prima. Le impostazioni (in %APPDATA%) non si toccano.
    /// </summary>
    internal static class Updater
    {
        public const string UpdatedArgument = "--aggiornato";

        private static string AppDir => Path.GetDirectoryName(Application.ExecutablePath);

        /// <summary>Scarica e verifica il pacchetto (in un thread a parte). Errore → eccezione con un messaggio chiaro.</summary>
        public static async Task<byte[]> DownloadAsync(UpdateCheck.Release release)
        {
            if (release.Sha256 == null) throw new NetException("GitHub non indica l'impronta del file: scaricalo dalla pagina");
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
            using (var r = await Net.GetHeadersAsync(new Uri(release.DownloadUrl), false, TimeSpan.FromSeconds(30), cts.Token).ConfigureAwait(false))
            {
                if (!r.IsSuccessStatusCode) throw new NetException($"GitHub risponde HTTP {(int)r.StatusCode}");
                using (var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (var ms = new MemoryStream())
                {
                    try { await s.CopyToAsync(ms, 81920, cts.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { throw new NetException("Scaricamento troppo lento (più di 5 minuti)"); }
                    byte[] data = ms.ToArray();
                    string why = UpdateCheck.Verify(data, release);
                    if (why != null) throw new NetException("Il file scaricato non è valido: " + why);
                    return data;
                }
            }
        }

        /// <summary>
        /// Sostituisce i file del programma con quelli dello .zip. Prima si scrivono tutti accanto (".new"), poi si
        /// scambiano; a un errore si torna indietro. Va chiamato prima di uscire; poi <see cref="Restart"/>.
        /// </summary>
        public static void Install(byte[] zip)
        {
            string dir = AppDir;
            string root = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var files = new List<string>();   // destinazioni
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            {
                foreach (var entry in archive.Entries)
                {
                    string rel = UpdateCheck.PackagePath(entry.FullName);
                    if (rel == null) continue;
                    string target = Path.GetFullPath(Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var src = entry.Open())
                    using (var dst = File.Create(target + ".new"))
                        src.CopyTo(dst);
                    files.Add(target);
                }
            }
            if (!files.Exists(f => string.Equals(Path.GetFileName(f), "RadioTray.exe", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var f in files) TryDelete(f + ".new");
                throw new InvalidOperationException("nel pacchetto manca RadioTray.exe");
            }

            var moved = new List<string>();     // file vecchi messi da parte (.old)
            var placed = new List<string>();    // file nuovi già al loro posto
            try
            {
                foreach (var f in files)
                {
                    if (File.Exists(f))
                    {
                        TryDelete(f + ".old");
                        File.Move(f, f + ".old");
                        moved.Add(f);
                    }
                    File.Move(f + ".new", f);
                    placed.Add(f);
                }
            }
            catch
            {
                foreach (var f in placed) TryDelete(f);
                foreach (var f in moved) { try { File.Move(f + ".old", f); } catch (Exception e) { Log.Write("Ripristino non riuscito: " + f + ": " + e.Message); } }
                foreach (var f in files) TryDelete(f + ".new");
                throw;
            }
            Log.Write($"Aggiornamento installato: {files.Count} file sostituiti in {dir}");
        }

        /// <summary>Avvia la nuova versione, che aspetta l'uscita di questa.</summary>
        public static void Restart() =>
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, UpdatedArgument) { UseShellExecute = false, WorkingDirectory = AppDir });

        /// <summary>
        /// Dopo il riavvio: toglie i file .old/.new dell'aggiornamento (solo i tipi del pacchetto, solo nella cartella
        /// del programma). La vecchia copia può tenere bloccato il suo .exe per qualche istante: si riprova.
        /// </summary>
        public static void CleanUp()
        {
            Task.Run(async () =>
            {
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    bool left = false;
                    try
                    {
                        foreach (string ext in new[] { ".exe", ".dll", ".config", ".txt" })
                            foreach (string suffix in new[] { ".old", ".new" })
                                foreach (string f in Directory.GetFiles(AppDir, "*" + ext + suffix, SearchOption.TopDirectoryOnly))
                                {
                                    TryDelete(f);
                                    left |= File.Exists(f);
                                }
                    }
                    catch (Exception e) { Log.Write("Pulizia dopo l'aggiornamento non riuscita: " + e.Message); return; }
                    if (!left) return;
                    await Task.Delay(3000).ConfigureAwait(false);
                }
            });
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
