using System.IO.Compression;
using Urar.Application.Metadata;
using Urar.Application.Steam;
using Urar.Data;
using Urar.Data.Steam;

namespace Urar.Tests;

public sealed class SecurityTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _dir.Dispose();
    }

    private string P(string name) => System.IO.Path.Combine(_dir.Path, name);

    [Fact]
    public void Protected_text_is_not_readable_in_the_file_and_comes_back_exactly()
    {
        var protectedText = SecretFile.Protect("{\"ClientSecret\":\"topsecret\"}");

        Assert.Equal("{\"ClientSecret\":\"topsecret\"}", SecretFile.Unprotect(protectedText));
        if (OperatingSystem.IsWindows())
        {
            Assert.True(SecretFile.IsProtected(protectedText));
            Assert.DoesNotContain("topsecret", protectedText);
        }
    }

    [Fact]
    public void An_igdb_key_round_trips_and_an_old_plain_file_is_upgraded()
    {
        var path = P("igdb-key.json");
        File.WriteAllText(path, "{\"ClientId\":\"id1\",\"ClientSecret\":\"sec1\"}");
        var store = new MetadataCredentialStore(path);

        var loaded = store.Load();

        Assert.Equal(new MetadataCredentials("id1", "sec1"), loaded);
        if (OperatingSystem.IsWindows())
        {
            var onDisk = File.ReadAllText(path);
            Assert.True(SecretFile.IsProtected(onDisk));
            Assert.DoesNotContain("sec1", onDisk);
        }

        Assert.Equal(loaded, new MetadataCredentialStore(path).Load());
    }

    [Fact]
    public void Putting_the_previous_key_back_after_a_rejected_one_restores_it()
    {
        var store = new MetadataCredentialStore(P("igdb-key.json"));
        var good = new MetadataCredentials("id1", "sec1");
        store.Save(good);
        var previous = store.Load();

        store.Save(new MetadataCredentials("bad", "bad"));
        store.Save(previous);

        Assert.Equal(good, store.Load());
    }

    [Fact]
    public void A_rejected_first_key_leaves_no_key_behind()
    {
        var store = new MetadataCredentialStore(P("igdb-key.json"));
        var previous = store.Load();

        store.Save(new MetadataCredentials("bad", "bad"));
        store.Save(previous);

        Assert.Null(store.Load());
    }

    [Fact]
    public void A_steam_account_round_trips_and_an_old_plain_file_is_upgraded()
    {
        var path = P("steam-account.json");
        File.WriteAllText(path, "{\"SteamId\":\"7656\",\"ApiKey\":\"abcdef\"}");
        var store = new SteamAccountStore(path);

        Assert.Equal("abcdef", store.Load().ApiKey);
        if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain("abcdef", File.ReadAllText(path));
        }

        store.Save(new SteamAccountData("1", "newkey"));
        Assert.Equal("newkey", new SteamAccountStore(path).Load().ApiKey);
    }

    [Fact]
    public void A_key_file_that_cannot_be_opened_counts_as_no_key()
    {
        var path = P("igdb-key.json");
        File.WriteAllText(path, "URAR-DPAPI1:not-valid-data");

        Assert.Null(new MetadataCredentialStore(path).Load());
        Assert.False(new SteamAccountStore(path).Load().IsConnected);
    }

    [Fact]
    public async Task A_backup_that_does_not_match_its_checksums_is_refused()
    {
        var backup = await BackupWithChecksums("{\"library.db\":\"00\"}");

        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety")));
    }

    [Fact]
    public async Task An_older_backup_without_checksums_still_restores()
    {
        var backup = await BackupWithChecksums(null);

        var result = await LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety"));

        Assert.Equal(1, result.Info.GameCount);
    }

    [Fact]
    public async Task A_backup_carries_a_checksum_for_every_file()
    {
        var backup = await BackupWithChecksums("keep");

        using var zip = ZipFile.OpenRead(backup);
        using var reader = new StreamReader(zip.GetEntry("checksums.json")!.Open());
        var json = await reader.ReadToEndAsync();
        Assert.Contains("library.db", json);
        Assert.Contains("artwork/game1/cover.jpg", json);
    }

    [Fact]
    public async Task A_restore_that_unpacks_to_more_than_allowed_is_refused()
    {
        var backup = await BackupWithChecksums("keep");

        await Assert.ThrowsAsync<BackupException>(() =>
            LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety"), maxBytes: 10));
    }

    /// <summary>Makes a real backup, then replaces its checksums: null removes them, "keep" leaves them, other text is used as they are.</summary>
    private async Task<string> BackupWithChecksums(string? replacement)
    {
        var factory = UrarDatabase.CreateFactory(P("source.db"));
        await UrarDatabase.InitializeAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            db.Games.Add(new Urar.Domain.Games.Game { Name = "One" });
            await db.SaveChangesAsync();
        }

        var artwork = P("artwork");
        Directory.CreateDirectory(System.IO.Path.Combine(artwork, "game1"));
        File.WriteAllText(System.IO.Path.Combine(artwork, "game1", "cover.jpg"), "picture");
        var backup = P("my.urar");
        await LibraryBackup.CreateAsync(factory, artwork, backup, "0.1.0");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        if (replacement != "keep")
        {
            using var zip = ZipFile.Open(backup, ZipArchiveMode.Update);
            zip.GetEntry("checksums.json")!.Delete();
            if (replacement is not null)
            {
                var entry = zip.CreateEntry("checksums.json");
                using var writer = new StreamWriter(entry.Open());
                writer.Write(replacement);
            }
        }

        return backup;
    }
}
