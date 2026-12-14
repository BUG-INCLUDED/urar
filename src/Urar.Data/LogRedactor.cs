using System.Text.RegularExpressions;

namespace Urar.Data;

/// <summary>Hides keys, secrets and tokens in text before it is written to a log or shown in a crash report.</summary>
public static partial class LogRedactor
{
    public const string Hidden = "[hidden]";

    // key=abc, "client_secret": "abc", api_key: abc ...
    [GeneratedRegex("""(?<![A-Za-z0-9_])("?(?:client_?secret|client_?id|api_?key|key|secret|token|access_token|refresh_token|password)"?\s*[:=]\s*"?)([^"&\s,}]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex Pair();

    [GeneratedRegex(@"(Bearer\s+)[A-Za-z0-9._~+/=\-]+", RegexOptions.IgnoreCase)]
    private static partial Regex Bearer();

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        text = Pair().Replace(text, m => m.Groups[1].Value + Hidden);
        return Bearer().Replace(text, m => m.Groups[1].Value + Hidden);
    }
}
