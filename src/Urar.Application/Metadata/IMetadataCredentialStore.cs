namespace Urar.Application.Metadata;

/// <summary>The user's own Twitch developer key, which IGDB requires. It never leaves this computer except to sign in.</summary>
public sealed record MetadataCredentials(string ClientId, string ClientSecret);

public interface IMetadataCredentialStore
{
    MetadataCredentials? Load();

    /// <summary>Saves the key, or forgets it when null.</summary>
    void Save(MetadataCredentials? credentials);
}
