using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    /// <summary>
    /// La chiave di GitHub su Linux: nel portachiavi del desktop (con "secret-tool" di libsecret) oppure, se il portachiavi non c'è,
    /// in un file leggibile solo dall'utente. Nelle impostazioni resta scritto soltanto dove sta: "portachiavi" o "file".
    /// </summary>
    internal static partial class StationSync
    {
        public const string InKeyring = "portachiavi", InFile = "file";
        private static string KeyFile => Path.Combine(AppPaths.Folder, "chiave-github");

        /// <summary>secret-tool con i dati sullo standard input (mai negli argomenti, che si vedono nell'elenco dei processi); null se non riesce.</summary>
        private static async Task<string> SecretTool(string input, int seconds, params string[] arguments)
        {
            var info = new ProcessStartInfo("secret-tool") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in arguments) info.ArgumentList.Add(a);
            try
            {
                using (var p = Process.Start(info))
                using (var timer = new CancellationTokenSource(TimeSpan.FromSeconds(seconds)))
                {
                    try
                    {
                        if (input != null) await p.StandardInput.WriteAsync(input).ConfigureAwait(false);
                        p.StandardInput.Close();
                        var error = p.StandardError.ReadToEndAsync(timer.Token);
                        string output = await p.StandardOutput.ReadToEndAsync(timer.Token).ConfigureAwait(false);
                        await error.ConfigureAwait(false);
                        await p.WaitForExitAsync(timer.Token).ConfigureAwait(false);
                        return p.ExitCode == 0 ? output : null;
                    }
                    catch (OperationCanceledException) { p.Kill(); return null; }
                }
            }
            catch (Exception e) when (e is Win32Exception || e is IOException) { return null; }
        }

        /// <summary>Conserva la chiave; restituisce dove l'ha messa.</summary>
        public static async Task<string> StoreKey(string token)
        {
            await ForgetKey().ConfigureAwait(false);
            // il desktop può chiedere la password del portachiavi, o di crearne uno: si lascia il tempo di rispondere
            if (await SecretTool(token, 90, "store", "--label=RadioTray: chiave di GitHub", "app", "radiotray").ConfigureAwait(false) != null &&
                await ReadKey(InKeyring).ConfigureAwait(false) == token) return InKeyring;
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite };
            using (var f = new FileStream(KeyFile, options)) f.Write(Encoding.UTF8.GetBytes(token));
            return InFile;
        }

        /// <summary>La chiave, null se non si legge (per esempio portachiavi rimasto bloccato).</summary>
        public static async Task<string> ReadKey(string place)
        {
            try
            {
                string key = place == InFile ? (File.Exists(KeyFile) ? await File.ReadAllTextAsync(KeyFile).ConfigureAwait(false) : null)
                                             : await SecretTool(null, 90, "lookup", "app", "radiotray").ConfigureAwait(false);
                return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
            }
            catch (IOException) { return null; }
        }

        public static async Task ForgetKey()
        {
            await SecretTool(null, 10, "clear", "app", "radiotray").ConfigureAwait(false);
            try { File.Delete(KeyFile); } catch (IOException) { }
        }

        /// <summary>
        /// Prima sincronizzazione con l'elenco predefinito mai toccato: si dichiara già sincronizzato, così arrivano le stazioni
        /// degli altri computer senza mandare a loro quelle predefinite.
        /// </summary>
        public static void PrepareFirst(string defaults)
        {
            if (File.Exists(BasePath) || !File.Exists(AppPaths.Bookmarks)) return;
            string text = File.ReadAllText(AppPaths.Bookmarks);
            try
            {
                if (Json.Parse(text) is System.Collections.Generic.List<object> local && Json.Parse(defaults) is System.Collections.Generic.List<object> original &&
                    BookmarksSync.SameList(local, original)) Ui.WriteText(BasePath, text);
            }
            catch (Json.JsonException) { }
        }
    }
}
