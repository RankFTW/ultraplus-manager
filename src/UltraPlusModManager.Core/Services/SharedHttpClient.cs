#nullable enable
using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;

namespace UltraPlusModManager.Services
{
    /// <summary>
    /// Process-wide <see cref="HttpClient"/> backed by a <see cref="SocketsHttpHandler"/> with
    /// connection lifetime rotation so DNS updates propagate without socket exhaustion.
    /// Individual callers enforce timeouts via per-request <see cref="CancellationTokenSource"/>.
    /// </summary>
    public static class SharedHttpClient
    {
        public const string TrustedCloudFrontHost = "d25cpafae92g0h.cloudfront.net";
        public const string TrustedS3Host = "ultra-plus-mods.s3.amazonaws.com";
        public static readonly string[] TrustedDownloadHosts = { TrustedCloudFrontHost, TrustedS3Host };

        private static readonly Lazy<HttpClient> LazyClient = new(() =>
        {
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                ConnectTimeout = TimeSpan.FromSeconds(15),
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli
            };

            var client = new HttpClient(handler, disposeHandler: true)
            {
                // Let each caller supply its own CancellationTokenSource timeout so large
                // downloads aren't aborted at the 100-second default.
                Timeout = Timeout.InfiniteTimeSpan
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UltraPlusModManager/2.0");
            return client;
        });

        public static HttpClient Instance => LazyClient.Value;

        public static HttpRequestMessage CreateNoCacheRequest(HttpMethod method, string url)
        {
            var request = new HttpRequestMessage(method, url);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            return request;
        }
    }
}
