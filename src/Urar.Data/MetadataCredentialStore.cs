using System.Security.Cryptography;
using System.Text.Json;
using Urar.Application.Metadata;

namespace Urar.Data;

/// <summary>Keeps the user's IGDB key in a small file in URAR's data folder, next to the library.</summary>
public sealed class MetadataCredentialStore(string filePath) : IMetadataCredentialStore
{
    public static string DefaultPath => Path.Combine(UrarDatabase.DefaultDirectory, "igdb-key.json");

    public MetadataCredentials? Load()
    {
        try
        {
            if (File.Exists(filePath))
            {
                var raw = File.ReadAllText(filePath);
                if (JsonSerializer.Deserialize<MetadataCredentials>(SecretFile.Unprotect(raw)) is { } c
                    && !string.IsNullOrWhiteSpace(c.ClientId) && !string.IsNullOrWhiteSpace(c.ClientSecret))
                {
                    if (!SecretFile.IsProtected(raw))
                    {
                        Save(c);
                    }

                    return c;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or CryptographicException)
        {
            // A damaged file, or one made by another Windows user, is the same as no key.
        }

        return null;
    }

    public void Save(MetadataCredentials? credentials)
    {
        if (credentials is null)
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            return;
        }

        AtomicFile.WriteAllText(filePath, SecretFile.Protect(JsonSerializer.Serialize(credentials)));
    }
}
