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
            if (File.Exists(filePath)
                && JsonSerializer.Deserialize<MetadataCredentials>(File.ReadAllText(filePath)) is { } c
                && !string.IsNullOrWhiteSpace(c.ClientId) && !string.IsNullOrWhiteSpace(c.ClientSecret))
            {
                return c;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged file is the same as no key.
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

        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, JsonSerializer.Serialize(credentials));
    }
}
