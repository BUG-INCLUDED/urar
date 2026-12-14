using System.Net;

namespace Urar.Data;

/// <summary>One way to make web requests: the same User-Agent, a timeout on everything, failures written to the log.</summary>
public static class Network
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    public static string UserAgent => $"URAR/{AppInfo.Version} (+{AppInfo.Repository})";

    public static HttpClient CreateClient(TimeSpan? timeout = null)
    {
        var inner = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
        };
        var client = new HttpClient(new LoggingHandler(inner)) { Timeout = timeout ?? DefaultTimeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        return client;
    }

    /// <summary>Logs a failed or slow-to-fail request without its query string, which is where keys travel.</summary>
    private sealed class LoggingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var where = request.RequestUri?.GetLeftPart(UriPartial.Path) ?? "(unknown address)";
            try
            {
                var response = await base.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    AppLog.Warn($"{request.Method} {where} answered {(int)response.StatusCode}");
                }

                return response;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var reason = ex is OperationCanceledException or TaskCanceledException ? "timed out" : $"failed ({ex.GetType().Name}: {ex.Message})";
                AppLog.Warn($"{request.Method} {where} {reason}");
                throw;
            }
        }
    }
}
