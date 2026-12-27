using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;

namespace RadioTray
{
    /// <summary>Un errore di rete già tradotto in un messaggio per l'utente.</summary>
    internal sealed class NetException : Exception
    {
        public NetException(string message) : base(message) { }
    }

    /// <summary>Gli indirizzi HLS si riconoscono dal nome (la riproduzione la fa mpv).</summary>
    internal static class HlsSource
    {
        public static bool LooksLikeHls(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && u.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Le richieste a Internet dell'app (playlist e titoli). Usa il proxy delle variabili d'ambiente, se c'è.</summary>
    internal static class Net
    {
        public static readonly string Version = typeof(Net).Assembly.GetName().Version.ToString(3);
        public static readonly string UserAgent = "RadioTray-Linux/" + Version;
        public static HttpClient Client;   // le prove ne mettono uno finto

        static Net()
        {
            var handler = new SocketsHttpHandler { UseCookies = false, MaxAutomaticRedirections = 10, PooledConnectionLifetime = TimeSpan.FromMinutes(10) };
            Client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            Client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }

        /// <summary>Il proxy usato per questo indirizzo, oppure null se la connessione è diretta.</summary>
        public static string ProxyFor(Uri uri)
        {
            var proxy = HttpClient.DefaultProxy;
            if (proxy.IsBypassed(uri)) return null;
            var p = proxy.GetProxy(uri);
            return p == null || p == uri ? null : p.GetLeftPart(UriPartial.Authority);
        }

        public static async Task<HttpResponseMessage> GetHeadersAsync(Uri uri, bool icyMetadata, TimeSpan timeout, CancellationToken ct)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.TryAddWithoutValidation("Accept", "*/*");
            if (icyMetadata) request.Headers.TryAddWithoutValidation("Icy-MetaData", "1");
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                timer.CancelAfter(timeout);
                try
                {
                    return await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timer.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new NetException("La radio non risponde (tempo scaduto)");
                }
                catch (HttpRequestException e)
                {
                    throw new NetException(Describe(e));
                }
            }
        }

        public static bool IsHtml(HttpResponseMessage r) =>
            (r.Content.Headers.ContentType?.MediaType ?? "").Contains("html", StringComparison.OrdinalIgnoreCase);

        public static string ContentType(HttpResponseMessage r) => r.Content.Headers.ContentType?.ToString() ?? "";

        /// <summary>Come nell'app per Windows (il proxy qui non cambia il messaggio).</summary>
        public static string Describe(Exception e, bool viaProxy) => e is HttpRequestException h ? Describe(h) : e.Message;

        private static string Describe(HttpRequestException e)
        {
            if (e.HttpRequestError == HttpRequestError.NameResolutionError) return "Server non trovato (sei collegato a Internet?)";
            for (Exception x = e; x != null; x = x.InnerException)
            {
                if (x is AuthenticationException) return "Connessione https non riuscita (certificato o protocollo)";
                if (x is SocketException) return "Impossibile collegarsi";
                if (x is IOException && x.InnerException == null) return "Connessione interrotta";
            }
            return "Errore di rete: " + e.Message;
        }
    }
}
