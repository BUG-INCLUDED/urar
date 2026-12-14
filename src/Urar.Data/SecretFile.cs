using System.Security.Cryptography;
using System.Text;

namespace Urar.Data;

/// <summary>
/// Protects the text of key files with Windows' own data protection (DPAPI), tied to the signed-in Windows user:
/// the same file copied to another account or computer cannot be read. Older plain files are still read, and
/// are rewritten protected the next time they are saved.
/// </summary>
public static class SecretFile
{
    private const string Prefix = "URAR-DPAPI1:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("URAR key file v1");

    public static bool IsProtected(string text) => text.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Protect(string plainText)
    {
        if (!OperatingSystem.IsWindows())
        {
            // DPAPI only exists on Windows, which is what URAR runs on. Elsewhere (tests, CI) the text stays plain.
            return plainText;
        }

        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(bytes);
    }

    /// <summary>Returns the plain text. Throws <see cref="CryptographicException"/> when the file cannot be opened by this user.</summary>
    public static string Unprotect(string text)
    {
        if (!IsProtected(text))
        {
            return text;
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new CryptographicException("This file was protected by Windows and cannot be read here.");
        }

        try
        {
            var bytes = Convert.FromBase64String(text[Prefix.Length..].Trim());
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(bytes, Entropy, DataProtectionScope.CurrentUser));
        }
        catch (FormatException ex)
        {
            throw new CryptographicException("The protected file is damaged.", ex);
        }
    }
}
