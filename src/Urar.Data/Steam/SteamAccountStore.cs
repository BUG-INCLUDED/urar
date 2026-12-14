using System.Security.Cryptography;
using System.Text.Json;
using Urar.Application.Steam;

namespace Urar.Data.Steam;

/// <summary>Keeps the SteamID and key in a small file in URAR's data folder, like the IGDB key.</summary>
public sealed class SteamAccountStore(string filePath) : ISteamAccountStore
{
    public static string DefaultPath => Path.Combine(UrarDatabase.DefaultDirectory, "steam-account.json");

    public SteamAccountData Load()
    {
        try
        {
            if (File.Exists(filePath))
            {
                var raw = File.ReadAllText(filePath);
                if (JsonSerializer.Deserialize<SteamAccountData>(SecretFile.Unprotect(raw)) is { } data)
                {
                    if (!SecretFile.IsProtected(raw))
                    {
                        Save(data);
                    }

                    return data;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or CryptographicException)
        {
            // A damaged file, or one made by another Windows user, is the same as no account.
        }

        return new SteamAccountData();
    }

    public void Save(SteamAccountData data)
    {
        if (string.IsNullOrWhiteSpace(data.SteamId) && string.IsNullOrWhiteSpace(data.ApiKey))
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            return;
        }

        AtomicFile.WriteAllText(filePath, SecretFile.Protect(JsonSerializer.Serialize(data)));
    }
}
