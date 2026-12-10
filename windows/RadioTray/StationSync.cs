using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    /// <summary>
    /// Sincronizzazione di bookmarks.json con un Gist segreto di GitHub (vedi <see cref="BookmarksSync"/>).
    /// La chiave di GitHub è cifrata con l'utente di Windows (DPAPI): copiata su un altro PC non serve.
    /// </summary>
    internal static class StationSync
    {
        /// <summary>L'ultimo elenco sincronizzato: la base per capire che cosa è cambiato qui e altrove.</summary>
        public static string BasePath => Path.Combine(AppPaths.Folder, "bookmarks-sincronizzato.json");
        /// <summary>Gli ultimi brani preferiti sincronizzati (base dell'unione dei brani, condivisi anche con il sito).</summary>
        public static string TracksBasePath => Path.Combine(AppPaths.Folder, "brani-sincronizzati.json");
        /// <summary>Copia dell'elenco com'era prima della prima sincronizzazione che l'ha cambiato.</summary>
        public static string FirstBackupPath => Path.Combine(AppPaths.Folder, "bookmarks-prima-della-sincronizzazione.json");

        public sealed class Result
        {
            public string GistId, GistUrl;
            public string Changes;     // modifiche arrivate su questo computer, oppure null
            public bool Uploaded, Created;
            public string TracksChanges;   // brani preferiti arrivati o tolti altrove, oppure null
            public string PodcastJson;     // stato dei podcast unito a quello del Gist (lo salva l'app, che lo tiene in memoria)
            public string SeriesJson;      // serie seguite ed episodi visti, uniti a quelli del Gist (li salva l'app)
        }

        private sealed class GitHubException : Exception
        {
            public readonly int Status;
            public GitHubException(int status, string message) : base(message) { Status = status; }
        }

        public static string Protect(string token) =>
            Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) { Log.Write("Chiave di GitHub non leggibile: " + e.Message); return null; }
        }

        /// <summary>Le stazioni di questo computer sono cambiate dopo l'ultima sincronizzazione?</summary>
        public static bool LocalChanged()
        {
            try
            {
                if (!File.Exists(BasePath)) return true;
                var local = Json.Parse(File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8)) as List<object>;
                var baseDoc = Json.Parse(File.ReadAllText(BasePath, Encoding.UTF8)) as List<object>;
                return local == null || baseDoc == null || !BookmarksSync.SameList(local, baseDoc);
            }
            catch (Exception) { return true; }
        }

        public static void Forget()
        {
            try { if (File.Exists(BasePath)) File.Delete(BasePath); } catch (Exception) { }
            try { if (File.Exists(TracksBasePath)) File.Delete(TracksBasePath); } catch (Exception) { }
        }

        private static async Task<string> Send(string token, HttpMethod method, string url, string body)
        {
            var uri = new Uri(url);
            using (var request = new HttpRequestMessage(method, uri))
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
                request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
                if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                HttpResponseMessage r;
                try
                {
                    r = await Net.Client.SendAsync(request, cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw new NetException("GitHub non risponde (tempo scaduto)");
                }
                catch (HttpRequestException e)
                {
                    throw new NetException("GitHub non raggiungibile: " + Net.Describe(e, Net.ProxyFor(uri) != null));
                }
                using (r)
                {
                    string text = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!r.IsSuccessStatusCode) throw new GitHubException((int)r.StatusCode, BookmarksSync.ApiError((int)r.StatusCode, text));
                    return text;
                }
            }
        }

        private static async Task<BookmarksSync.GistInfo> GetGist(string token, string id)
        {
            try
            {
                return BookmarksSync.ParseGist(await Send(token, HttpMethod.Get, BookmarksSync.ApiGists + "/" + Uri.EscapeDataString(id), null).ConfigureAwait(false));
            }
            catch (GitHubException e) when (e.Status == 404)
            {
                return null;   // eliminato da GitHub: se ne cerca o se ne crea un altro
            }
        }

        private static List<object> ParseList(string text, string what)
        {
            if (Bookmarks.Parse(text, out string error) == null) throw new NetException(what + " ha un errore: " + error);
            return (List<object>)Json.Parse(text);
        }

        private static FavoriteTracks LocalTracks() => FavoriteTracks.FromFile(AppPaths.Favorites, out _) ?? new FavoriteTracks();

        private static PodcastState LocalPodcasts()
        {
            try { return File.Exists(AppPaths.Podcasts) ? PodcastState.Parse(File.ReadAllText(AppPaths.Podcasts, Encoding.UTF8)) : new PodcastState(); }
            catch (IOException) { return new PodcastState(); }
        }

        private static SeriesState LocalSeries()
        {
            try { return File.Exists(AppPaths.Series) ? SeriesState.Parse(File.ReadAllText(AppPaths.Series, Encoding.UTF8)) : new SeriesState(); }
            catch (IOException) { return new SeriesState(); }
        }

        /// <summary>Una sincronizzazione completa (in un thread a parte). Errore → eccezione con un messaggio chiaro.</summary>
        public static async Task<Result> RunAsync(string token, string gistId)
        {
            var result = new Result();
            BookmarksSync.GistInfo gist = gistId != null ? await GetGist(token, gistId).ConfigureAwait(false) : null;
            if (gist == null)
            {
                string found = BookmarksSync.FindGistId(await Send(token, HttpMethod.Get, BookmarksSync.ApiGists + "?per_page=100", null).ConfigureAwait(false));
                if (found != null) gist = await GetGist(token, found).ConfigureAwait(false);
            }

            var local = ParseList(File.ReadAllText(AppPaths.Bookmarks, Encoding.UTF8), "Il file delle stazioni di questo computer");
            if (gist == null)
            {
                // primo computer: si crea il Gist segreto con le stazioni di qui
                string content = Json.Write(BookmarksSync.Shared(local));
                string tracks = LocalTracks().ToJson();
                gist = BookmarksSync.ParseGist(await Send(token, HttpMethod.Post, BookmarksSync.ApiGists,
                                                          BookmarksSync.GistBody(content, tracks, LocalPodcasts().ToJson(), true)).ConfigureAwait(false));
                if (gist == null) throw new NetException("GitHub non ha creato l'elenco");
                Ui.WriteText(BasePath, content);
                Ui.WriteText(TracksBasePath, tracks);
                result.GistId = gist.Id;
                result.GistUrl = gist.HtmlUrl;
                result.Created = result.Uploaded = true;
                Log.Write("Sincronizzazione: creato l'elenco su GitHub " + gist.HtmlUrl);
                return result;
            }
            result.GistId = gist.Id;
            result.GistUrl = gist.HtmlUrl;

            string remoteText = gist.Content;
            if (remoteText != null && gist.Truncated && gist.RawUrl != null)
                remoteText = await Send(token, HttpMethod.Get, gist.RawUrl, null).ConfigureAwait(false);
            var remote = remoteText != null ? ParseList(remoteText, "L'elenco su GitHub") : new List<object>();

            List<object> baseDoc = null;
            if (remoteText != null && File.Exists(BasePath))
            {
                try { baseDoc = Json.Parse(File.ReadAllText(BasePath, Encoding.UTF8)) as List<object>; }
                catch (Exception e) { Log.Write("Base della sincronizzazione non leggibile, si riparte da capo: " + e.Message); }
            }
            // se la stessa stazione è cambiata qui e altrove, vince la modifica più recente
            DateTime remoteTime = BookmarksSync.ParseTime(gist.UpdatedAt) ?? DateTime.MinValue;
            bool localWins = File.GetLastWriteTimeUtc(AppPaths.Bookmarks) > remoteTime;
            var merged = BookmarksSync.Merge(baseDoc, local, remote, localWins);
            string mergedText = Json.Write(merged);

            // brani preferiti: stessa unione a tre vie, nel secondo file del Gist
            string remoteTracksText = gist.TracksContent;
            if (remoteTracksText != null && gist.TracksTruncated && gist.TracksRawUrl != null)
                remoteTracksText = await Send(token, HttpMethod.Get, gist.TracksRawUrl, null).ConfigureAwait(false);
            var remoteTracks = remoteTracksText != null ? FavoriteTracks.Parse(remoteTracksText, out _) ?? new FavoriteTracks() : new FavoriteTracks();
            var localTracks = LocalTracks();
            FavoriteTracks baseTracks = null;
            if (remoteTracksText != null && File.Exists(TracksBasePath)) baseTracks = FavoriteTracks.FromFile(TracksBasePath, out _);
            var mergedTracks = FavoriteTracks.SyncMerge(baseTracks, localTracks, remoteTracks);
            bool uploadTracks = remoteTracksText == null || !mergedTracks.SameTracks(remoteTracks);

            bool uploadStations = remoteText == null || BookmarksSync.Canonical(merged) != BookmarksSync.Canonical(BookmarksSync.Shared(remote));
            // podcast: posizioni, ascoltate e coda unite con quelle del sito e degli altri computer
            string remotePodcastText = gist.PodcastContent;
            if (remotePodcastText != null && gist.PodcastTruncated && gist.PodcastRawUrl != null)
                remotePodcastText = await Send(token, HttpMethod.Get, gist.PodcastRawUrl, null).ConfigureAwait(false);
            var remotePodcasts = PodcastState.Parse(remotePodcastText);
            var mergedPodcasts = PodcastState.Merge(LocalPodcasts(), remotePodcasts);
            bool uploadPodcasts = remotePodcastText == null ? mergedPodcasts.Positions.Count + mergedPodcasts.Done.Count + mergedPodcasts.Queue.Count > 0
                                                            : !mergedPodcasts.Same(remotePodcasts);
            result.PodcastJson = mergedPodcasts.ToJson();
            // serie TV: seguite e viste, unite con quelle del sito delle serie
            string remoteSeriesText = gist.SeriesContent;
            if (remoteSeriesText != null && gist.SeriesTruncated && gist.SeriesRawUrl != null)
                remoteSeriesText = await Send(token, HttpMethod.Get, gist.SeriesRawUrl, null).ConfigureAwait(false);
            var remoteSeries = SeriesState.Parse(remoteSeriesText);
            var mergedSeries = SeriesState.Merge(LocalSeries(), remoteSeries);
            bool uploadSeries = remoteSeriesText == null ? mergedSeries.Follow.Count + mergedSeries.Seen.Count > 0 : !mergedSeries.Same(remoteSeries);
            result.SeriesJson = mergedSeries.ToJson();
            if (uploadStations || uploadTracks || uploadPodcasts || uploadSeries)
            {
                await Send(token, new HttpMethod("PATCH"), BookmarksSync.ApiGists + "/" + Uri.EscapeDataString(gist.Id),
                           BookmarksSync.GistBody(uploadStations ? mergedText : null, uploadTracks ? mergedTracks.ToJson() : null,
                                                  uploadPodcasts ? mergedPodcasts.ToJson() : null, uploadSeries ? mergedSeries.ToJson() : null, false)).ConfigureAwait(false);
                result.Uploaded = true;
            }
            if (!mergedTracks.SameTracks(localTracks))
            {
                int added = mergedTracks.Tracks.Count(t => localTracks.Find(t.Title, t.Artist) == null);
                int removed = localTracks.Tracks.Count(t => mergedTracks.Find(t.Title, t.Artist) == null);
                // si tengono le date e le stazioni di qui per i brani che c'erano già
                var final = new FavoriteTracks();
                foreach (var t in mergedTracks.Tracks)
                {
                    var mine = localTracks.Find(t.Title, t.Artist) ?? t;
                    final.Add(mine.Title, mine.Artist, mine.Station, mine.Added, out _);
                }
                Ui.WriteText(AppPaths.Favorites, final.ToJson());
                result.TracksChanges = string.Join(", ", new[] { added > 0 ? $"{added} brani preferiti aggiunti" : null,
                                                                 removed > 0 ? $"{removed} tolti" : null }.Where(x => x != null));
            }
            Ui.WriteText(TracksBasePath, mergedTracks.ToJson());

            var newLocal = BookmarksSync.WithLocalImages(merged, local);
            if (BookmarksSync.Canonical(newLocal) != BookmarksSync.Canonical(local))
            {
                if (!File.Exists(FirstBackupPath)) File.Copy(AppPaths.Bookmarks, FirstBackupPath);
                File.Copy(AppPaths.Bookmarks, AppPaths.Bookmarks + ".bak", true);
                Ui.WriteText(AppPaths.Bookmarks, Json.Write(newLocal));
                result.Changes = BookmarksSync.DescribeChanges(local, newLocal) ?? "elenco aggiornato";
            }
            Ui.WriteText(BasePath, mergedText);
            Log.Write($"Sincronizzazione riuscita: {(result.Uploaded ? "inviate le modifiche" : "niente da inviare")}, " +
                      (result.Changes ?? "nessuna novità da GitHub"));
            return result;
        }
    }
}
