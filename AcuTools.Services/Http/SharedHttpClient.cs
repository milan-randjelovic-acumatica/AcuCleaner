using System.Net.Http;

namespace AcuTools.Services.Http
{
    /// <summary>
    /// Process-wide <see cref="HttpClient"/> instances. Creating a client per request exhausts sockets and skips connection reuse,
    /// so all services share these. Timeouts are applied per request through <see cref="SendAsync"/> because they cannot be changed
    /// on a client once it has sent a request.
    /// </summary>
    internal static class SharedHttpClient
    {
        /// <summary>Follows redirects.</summary>
        public static HttpClient Default { get; }

        /// <summary>Returns redirect responses as-is so the caller can read the Location header.</summary>
        public static HttpClient NoRedirect { get; }

        static SharedHttpClient()
        {
#if NETFRAMEWORK
            // .NET Framework 4.7.2 does not enable TLS 1.2 by default, which GitHub and Microsoft endpoints require.
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
            Default = Create(allowAutoRedirect: true);
            NoRedirect = Create(allowAutoRedirect: false);
        }

        private static HttpClient Create(bool allowAutoRedirect)
        {
#if NETFRAMEWORK
            var handler = new HttpClientHandler { AllowAutoRedirect = allowAutoRedirect };
#else
            // Recycle pooled connections periodically so DNS changes are picked up.
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = allowAutoRedirect,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            };
#endif
            var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AcuTools");
            return client;
        }

        /// <summary>Sends the request, cancelling it if no response headers arrive within <paramref name="timeout"/>.</summary>
        public static async Task<HttpResponseMessage> SendAsync(
            HttpClient client,
            HttpRequestMessage request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            using (var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeoutSource.CancelAfter(timeout);
                try
                {
                    return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"The request to {request.RequestUri} timed out after {timeout.TotalSeconds:F0} seconds.");
                }
            }
        }

        public static Task<HttpResponseMessage> GetAsync(HttpClient client, string url, TimeSpan timeout, CancellationToken cancellationToken)
            => SendAsync(client, new HttpRequestMessage(HttpMethod.Get, url), timeout, cancellationToken);
    }
}
