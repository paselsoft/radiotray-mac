using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace RadioTray
{
    /// <summary>I Gist di GitHub, in memoria: elenco, lettura, creazione, modifica.</summary>
    internal sealed class FakeGitHub : HttpMessageHandler
    {
        public const string Token = "ghp_provaprovaprovaprova";
        public Dictionary<string, string> Files;   // null = il Gist non c'è
        public int Writes;
        private DateTime _updated = DateTime.UtcNow;

        private string Gist() => Json.Write(new Dictionary<string, object>
        {
            ["id"] = "abc", ["html_url"] = "https://gist.github.com/abc", ["updated_at"] = _updated.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            ["files"] = Files.ToDictionary(f => f.Key, f => (object)new Dictionary<string, object> { ["filename"] = f.Key, ["content"] = f.Value, ["truncated"] = false, ["raw_url"] = "" }),
        });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            HttpResponseMessage Reply(int code, string body) => new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(body, Encoding.UTF8, "application/json"), RequestMessage = r };
            if (r.Headers.Authorization?.Parameter != Token) return Reply(401, "{\"message\":\"Bad credentials\"}");
            string path = r.RequestUri.AbsolutePath;
            if (r.Method == HttpMethod.Get) return path == "/gists" ? Reply(200, Files == null ? "[]" : "[" + Gist() + "]") : Files != null && path == "/gists/abc" ? Reply(200, Gist()) : Reply(404, "{}");
            var body = (Dictionary<string, object>)Json.Parse(await r.Content.ReadAsStringAsync(ct));
            Files ??= new Dictionary<string, string>();
            foreach (var f in (Dictionary<string, object>)body["files"]) Files[f.Key] = (string)((Dictionary<string, object>)f.Value)["content"];
            Writes++;
            _updated = DateTime.UtcNow;
            return Reply(200, Gist());
        }
    }

    internal static class Prove
    {
        private static int _checks, _failures;
        private static void Eq(object got, object want, string what)
        {
            _checks++;
            if (Equals(got, want)) return;
            _failures++;
            Console.WriteLine($"ERRORE {what}: \"{got}\" invece di \"{want}\"");
        }

        private static string Stations(params string[] names) =>
            Json.Write(new List<object> { new Dictionary<string, object> { ["group"] = "Radio", ["stations"] = names.Select(n => (object)new Dictionary<string, object> { ["name"] = n, ["url"] = "https://esempio.it/" + n }).ToList() } });
        private static string Local() => string.Join(",", Bookmarks.FromFile(AppPaths.Bookmarks, out _).Groups.SelectMany(g => g.Stations).Select(s => s.Name));
        private static string Remote(FakeGitHub g) => string.Join(",", Bookmarks.Parse(g.Files[BookmarksSync.GistFileName], out _).Groups.SelectMany(x => x.Stations).Select(s => s.Name));
        private static FavoriteTracks Tracks(params string[] titles) { var t = new FavoriteTracks(); foreach (string x in titles) t.Add(x, "Artista", "Radio", DateTime.UtcNow, out _); return t; }

        /// <summary>Con l'argomento "portachiavi": prova quello vero del desktop (serve un portachiavi sbloccato).</summary>
        private static async Task<int> Keyring()
        {
            Eq(await StationSync.StoreKey(FakeGitHub.Token), StationSync.InKeyring, "chiave nel portachiavi");
            Eq(await StationSync.ReadKey(StationSync.InKeyring), FakeGitHub.Token, "chiave riletta dal portachiavi");
            await StationSync.ForgetKey();
            Eq(await StationSync.ReadKey(StationSync.InKeyring), null, "chiave tolta dal portachiavi");
            Console.WriteLine($"portachiavi: {_checks} controlli, {_failures} falliti");
            return _failures == 0 ? 0 : 1;
        }

        private static async Task<int> Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "portachiavi") return await Keyring();
            if (args.Length > 1 && args[0] == "finestra") return WindowTests.Run(args[1]);
            string home = Directory.CreateTempSubdirectory("radiotray-prove").FullName;
            Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", home);
            Environment.SetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS", "unix:path=/nessuno");   // niente portachiavi
            AppPaths.Ensure();
            Eq(AppPaths.Folder, Path.Combine(home, "RadioTray"), "cartella dei dati");

            var hub = new FakeGitHub();
            Net.Client = new HttpClient(hub);
            Task<StationSync.Result> Sync() => StationSync.RunAsync(FakeGitHub.Token, null);

            // computer nuovo con l'elenco predefinito: arrivano le stazioni degli altri, le predefinite non vanno a nessuno
            string defaults = Stations("Predefinita1", "Predefinita2", "Comune");
            hub.Files = new Dictionary<string, string> { [BookmarksSync.GistFileName] = Stations("Comune", "Mia1", "Mia2"), [BookmarksSync.TracksFileName] = Tracks("Uno", "Due").ToJson(), ["altro.txt"] = "x" };
            Ui.WriteText(AppPaths.Bookmarks, defaults);
            Ui.WriteText(AppPaths.Favorites, Tracks("Tre").ToJson());
            StationSync.PrepareFirst(defaults);
            var r = await Sync();
            Eq(Local(), "Comune,Mia1,Mia2", "prima sincronizzazione: qui");
            Eq(Remote(hub), "Comune,Mia1,Mia2", "prima sincronizzazione: GitHub");
            Eq(FavoriteTracks.FromFile(AppPaths.Favorites, out _).Tracks.Count, 3, "brani uniti");
            Eq(FavoriteTracks.Parse(hub.Files[BookmarksSync.TracksFileName], out _).Tracks.Count, 3, "brani su GitHub");
            Eq(hub.Files["altro.txt"], "x", "gli altri file del Gist non si toccano");
            Eq(r.GistId, "abc", "Gist trovato");

            // niente di nuovo: non si scrive
            int writes = hub.Writes;
            r = await Sync();
            Eq(r.Changes, null, "nessuna novità");
            Eq(hub.Writes, writes, "nessuna scrittura inutile");
            Eq(StationSync.LocalChanged(), false, "elenco uguale");

            // aggiunta qui e tolta altrove
            Ui.WriteText(AppPaths.Bookmarks, Stations("Comune", "Mia1", "Mia2", "Linux"));
            hub.Files[BookmarksSync.GistFileName] = Stations("Comune", "Mia2");
            Eq(StationSync.LocalChanged(), true, "elenco cambiato");
            await Sync();
            Eq(Local(), "Comune,Mia2,Linux", "modifiche unite: qui");
            Eq(Remote(hub), "Comune,Mia2,Linux", "modifiche unite: GitHub");

            // editor aperto mentre arriva una sincronizzazione: si tengono le modifiche di tutti e due
            string Names(string json) => string.Join(",", Bookmarks.Parse(json, out _).Groups.SelectMany(g => g.Stations).Select(s => s.Name));
            string before = Stations("A", "B", "C");
            Eq(Names(BookmarksSync.MergeEdited(before, Stations("A", "C", "Mia"), before)), "A,C,Mia", "editor: niente di nuovo");
            Eq(string.Join(",", Names(BookmarksSync.MergeEdited(before, Stations("A", "C", "Mia"), Stations("A", "B", "C", "Arrivata"))).Split(',').OrderBy(x => x)), "A,Arrivata,C,Mia", "editor: stazione arrivata intanto");
            Eq(Names(BookmarksSync.MergeEdited(before, Stations("A", "B", "C", "Mia"), Stations("A", "C"))), "A,C,Mia", "editor: stazione tolta altrove");
            Eq(Names(BookmarksSync.MergeEdited(before, Stations("A"), null)), "A", "editor: file sparito");

            // elenco predefinito già modificato a mano: è dell'utente, si unisce
            StationSync.Forget();
            Ui.WriteText(AppPaths.Bookmarks, Stations("Predefinita1", "Comune", "Aggiunta"));
            StationSync.PrepareFirst(defaults);
            Eq(File.Exists(StationSync.BasePath), false, "elenco personale: nessuna base");
            await Sync();
            Eq(string.Join(",", Local().Split(',').OrderBy(x => x)), "Aggiunta,Comune,Linux,Mia2,Predefinita1", "elenchi uniti");

            // nessun Gist: si crea
            hub.Files = null;
            StationSync.Forget();
            r = await Sync();
            Eq(r.Created, true, "Gist creato");
            Eq(Remote(hub).Split(',').Length, 5, "Gist con le stazioni di qui");

            string error = null;
            try { await StationSync.RunAsync("ghp_sbagliata", null); } catch (Exception e) { error = e.Message; }
            Eq(error?.StartsWith("La chiave di GitHub non è valida"), true, "chiave sbagliata");

            // chiave senza portachiavi: file leggibile solo dall'utente
            string place = await StationSync.StoreKey(FakeGitHub.Token);
            Eq(place, StationSync.InFile, "senza portachiavi si usa il file");
            string file = Path.Combine(AppPaths.Folder, "chiave-github");
            Eq(File.GetUnixFileMode(file), UnixFileMode.UserRead | UnixFileMode.UserWrite, "permessi del file");
            Eq(await StationSync.ReadKey(place), FakeGitHub.Token, "chiave riletta");
            await StationSync.ForgetKey();
            Eq(await StationSync.ReadKey(place), null, "chiave tolta");
            Eq(File.ReadAllText(AppPaths.LogFile).Contains("ghp_"), false, "la chiave non è nel registro");

            // nuova versione: il pacchetto giusto per la distribuzione
            const string release = "{\"tag_name\":\"v1.50.0\",\"html_url\":\"https://github.com/x\",\"assets\":[" +
                "{\"name\":\"RadioTray-Windows-0.40.0.zip\",\"browser_download_url\":\"https://github.com/w.zip\",\"size\":1}," +
                "{\"name\":\"RadioTray-Linux-0.9.1.deb\",\"browser_download_url\":\"https://github.com/l.deb\",\"size\":2}," +
                "{\"name\":\"RadioTray-Linux-0.9.1.pkg.tar.zst\",\"browser_download_url\":\"https://github.com/l.zst\",\"size\":3}]}";
            Eq(UpdateCheck.ParseLinux(release, "deb")?.DownloadUrl, "https://github.com/l.deb", "pacchetto per Debian");
            Eq(UpdateCheck.ParseLinux(release, "pkg.tar.zst")?.FileName, "RadioTray-Linux-0.9.1.pkg.tar.zst", "pacchetto per Arch");
            Eq(UpdateCheck.ParseLinux(release, "deb")?.WindowsVersion, "0.9.1", "versione per Linux");
            Eq(UpdateCheck.Parse(release)?.WindowsVersion, "0.40.0", "versione per Windows");
            Eq(UpdateCheck.ParseLinux(release.Replace("Linux", "Altro"), "deb") == null, true, "release senza Linux");

            Eq(Startup.IsEnabled, false, "avvio automatico spento");
            Startup.Set(true);
            Eq(Startup.IsEnabled, true, "avvio automatico acceso");
            File.AppendAllText(Path.Combine(home, "autostart", "radiotray.desktop"), "Hidden=true\n");   // come fa XFCE quando lo si toglie dalle sue impostazioni
            Eq(Startup.IsEnabled, false, "tolto dalle impostazioni di XFCE");
            Startup.Set(true);
            Eq(Startup.IsEnabled, true, "riacceso");
            Startup.Set(false);
            Eq(Startup.IsEnabled, false, "rispento");

            Directory.Delete(home, true);
            Console.WriteLine($"{_checks} controlli, {_failures} falliti");
            return _failures == 0 ? 0 : 1;
        }
    }
}
