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
            if (File.Exists(filePath) && JsonSerializer.Deserialize<SteamAccountData>(File.ReadAllText(filePath)) is { } data)
            {
                return data;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged file is the same as no account.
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

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, JsonSerializer.Serialize(data));
    }
}
