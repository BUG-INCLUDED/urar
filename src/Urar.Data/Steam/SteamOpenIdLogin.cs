using System.Collections.Specialized;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Urar.Application.Steam;

namespace Urar.Data.Steam;

/// <summary>
/// Steam's OpenID sign-in. The user signs in on Steam's own page in the browser; Steam sends the browser back to a
/// temporary address on this computer, and URAR asks Steam to confirm the reply. No password and no server involved.
/// </summary>
public sealed class SteamOpenIdLogin(HttpClient http) : ISteamLogin
{
    private const string Endpoint = "https://steamcommunity.com/openid/login";
    private const string IdPrefix = "https://steamcommunity.com/openid/id/";
    private const string IdentifierSelect = "http://specs.openid.net/auth/2.0/identifier_select";

    public async Task<string> SignInAsync(Action<string> openUrl, CancellationToken ct = default)
    {
        var port = FreePort();
        var root = $"http://127.0.0.1:{port}/";
        using var listener = new HttpListener();
        listener.Prefixes.Add(root);
        listener.Start();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        using var stop = timeout.Token.Register(listener.Close);

        openUrl(BuildLoginUrl(root + "steam-login", root));

        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                ct.ThrowIfCancellationRequested();
                throw new SteamApiException("The Steam sign-in timed out. Try again.");
            }

            var query = context.Request.QueryString;
            if (query["openid.mode"] is not { } mode)
            {
                Respond(context, "URAR is waiting for Steam.");
                continue;
            }

            if (mode != "id_res")
            {
                Respond(context, "Sign-in was cancelled. You can close this tab.");
                throw new SteamApiException("The Steam sign-in was cancelled.");
            }

            var id = await VerifyAsync(query, ct);
            Respond(context, id is null
                ? "Steam could not confirm the sign-in. You can close this tab."
                : "You are signed in. You can close this tab and go back to URAR.");
            return id ?? throw new SteamApiException("Steam did not confirm the sign-in.");
        }
    }

    public static string BuildLoginUrl(string returnTo, string realm)
    {
        var parts = new Dictionary<string, string>
        {
            ["openid.ns"] = "http://specs.openid.net/auth/2.0",
            ["openid.mode"] = "checkid_setup",
            ["openid.return_to"] = returnTo,
            ["openid.realm"] = realm,
            ["openid.identity"] = IdentifierSelect,
            ["openid.claimed_id"] = IdentifierSelect,
        };
        return Endpoint + "?" + string.Join("&", parts.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));
    }

    /// <summary>The numeric SteamID from Steam's claimed identity address, or null when it is not one.</summary>
    public static string? ReadSteamId(string? claimedId)
    {
        if (claimedId is null || !claimedId.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var id = claimedId[IdPrefix.Length..];
        return id.Length is >= 15 and <= 20 && id.All(char.IsAsciiDigit) ? id : null;
    }

    private async Task<string?> VerifyAsync(NameValueCollection query, CancellationToken ct)
    {
        var id = ReadSteamId(query["openid.claimed_id"]);
        if (id is null)
        {
            return null;
        }

        var form = new List<KeyValuePair<string, string>>();
        foreach (var key in query.AllKeys)
        {
            if (key is { } k && k.StartsWith("openid.", StringComparison.Ordinal))
            {
                form.Add(new(k, k == "openid.mode" ? "check_authentication" : query[k] ?? string.Empty));
            }
        }

        try
        {
            using var response = await http.PostAsync(Endpoint, new FormUrlEncodedContent(form), ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            return text.Contains("is_valid:true", StringComparison.Ordinal) ? id : null;
        }
        catch (HttpRequestException)
        {
            throw new SteamApiException("Could not reach Steam to confirm the sign-in.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new SteamApiException("Steam took too long to confirm the sign-in. Try again.");
        }
    }

    private static void Respond(HttpListenerContext context, string message)
    {
        var html = $"<!doctype html><meta charset=\"utf-8\"><title>URAR</title><body style=\"font-family:sans-serif;background:#111;color:#eee;padding:48px\"><h2>{message}</h2></body>";
        var bytes = Encoding.UTF8.GetBytes(html);
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes);
        context.Response.Close();
    }

    private static int FreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }
}
