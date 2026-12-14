using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Urar.Data;

/// <summary>What a backup says about itself.</summary>
public sealed record BackupInfo(int Format, string AppVersion, int SchemaVersion, DateTime CreatedUtc, int GameCount);

public sealed record RestoreResult(BackupInfo Info, string? SafetyCopy);

/// <summary>A backup file that cannot be used. The message is written for the person using URAR.</summary>
public sealed class BackupException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A .urar file is a zip: a manifest, the library database and the artwork. Credentials and settings are not included.
/// Restoring first keeps a copy of the current library, and refuses backups from a newer URAR.
/// </summary>
public static class LibraryBackup
{
    public const string Extension = ".urar";
    public const int Format = 1;
    private const string ManifestName = "manifest.json";
    private const string DatabaseName = "library.db";
    private const string ArtworkPrefix = "artwork/";
    private const string ChecksumsName = "checksums.json";

    /// <summary>The most a restore will write to disk (64 GiB). Protects against a file that unpacks to far more than it claims.</summary>
    public const long DefaultMaxRestoreBytes = 64L * 1024 * 1024 * 1024;

    public static async Task<BackupInfo> CreateAsync(
        IDbContextFactory<UrarDbContext> factory, string artworkDirectory, string targetPath, string appVersion, CancellationToken ct = default)
    {
        var temp = Path.Combine(Path.GetTempPath(), "urar-backup-" + Guid.NewGuid().ToString("N") + ".db");
        var partial = targetPath + ".tmp";
        try
        {
            BackupInfo info;
            await using (var db = await factory.CreateDbContextAsync(ct))
            {
                await UrarDatabase.VacuumIntoAsync(db, temp, ct);
                var version = await UrarDatabase.GetVersionAsync(factory, ct);
                info = new BackupInfo(Format, appVersion, version, DateTime.UtcNow, await db.Games.CountAsync(ct));
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(targetPath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var checksums = new Dictionary<string, string>();
            await using (var stream = File.Create(partial))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var manifest = zip.CreateEntry(ManifestName);
                await using (var writer = manifest.Open())
                {
                    await JsonSerializer.SerializeAsync(writer, info, cancellationToken: ct);
                }

                zip.CreateEntryFromFile(temp, DatabaseName, CompressionLevel.Optimal);
                checksums[DatabaseName] = await HashFileAsync(temp, ct);
                if (Directory.Exists(artworkDirectory))
                {
                    foreach (var file in Directory.EnumerateFiles(artworkDirectory, "*", SearchOption.AllDirectories))
                    {
                        ct.ThrowIfCancellationRequested();
                        var relative = Path.GetRelativePath(artworkDirectory, file).Replace('\\', '/');
                        zip.CreateEntryFromFile(file, ArtworkPrefix + relative, CompressionLevel.NoCompression);
                        checksums[ArtworkPrefix + relative] = await HashFileAsync(file, ct);
                    }
                }

                // A SHA-256 per file, so a restore can tell a damaged backup from a good one.
                var sums = zip.CreateEntry(ChecksumsName);
                await using var sumsWriter = sums.Open();
                await JsonSerializer.SerializeAsync(sumsWriter, checksums, cancellationToken: ct);
            }

            File.Move(partial, targetPath, overwrite: true);
            return info;
        }
        finally
        {
            TryDelete(temp);
            TryDelete(partial);
        }
    }

    /// <summary>Reads the manifest and checks the file is a backup this URAR can restore.</summary>
    public static BackupInfo ReadInfo(string backupPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(backupPath);
            var manifest = zip.GetEntry(ManifestName) ?? throw new BackupException("This file is not a URAR backup.");
            if (zip.GetEntry(DatabaseName) is null)
            {
                throw new BackupException("This backup has no library in it.");
            }

            using var stream = manifest.Open();
            var info = JsonSerializer.Deserialize<BackupInfo>(stream) ?? throw new BackupException("This file is not a URAR backup.");
            if (info.Format != Format)
            {
                throw new BackupException("This backup was made by a different version of URAR and cannot be restored here.");
            }

            if (info.SchemaVersion > SchemaMigrations.Latest)
            {
                throw new BackupException("This backup was made by a newer version of URAR. Update URAR, then restore it.");
            }

            return info;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            throw new BackupException("This file is not a readable URAR backup.", ex);
        }
    }

    /// <summary>
    /// Replaces the library and artwork with the backup's. The current library is copied to <paramref name="safetyDirectory"/>
    /// first, and the current artwork folder is kept beside the new one. URAR must be restarted afterwards.
    /// </summary>
    public static async Task<RestoreResult> RestoreAsync(
        string backupPath, string databasePath, string artworkDirectory, string safetyDirectory, CancellationToken ct = default, long? maxBytes = null)
    {
        var info = ReadInfo(backupPath);
        var root = Path.GetDirectoryName(Path.GetFullPath(databasePath))!;
        var staging = Path.Combine(root, ".restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var stagedDatabase = Path.Combine(staging, DatabaseName);
            var stagedArtwork = Path.Combine(staging, "artwork");
            Directory.CreateDirectory(stagedArtwork);
            Extract(backupPath, stagedDatabase, stagedArtwork, maxBytes ?? DefaultMaxRestoreBytes, ct);
            CheckDatabase(stagedDatabase);

            string? safety = null;
            if (File.Exists(databasePath))
            {
                safety = await CopyCurrentAsync(databasePath, safetyDirectory, ct);
            }

            SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                TryDelete(databasePath + suffix);
            }

            File.Copy(stagedDatabase, databasePath, overwrite: true);
            SwapArtwork(stagedArtwork, artworkDirectory);
            return new RestoreResult(info, safety);
        }
        finally
        {
            try
            {
                Directory.Delete(staging, recursive: true);
            }
            catch (IOException)
            {
                // A leftover staging folder is harmless.
            }
        }
    }

    private static void Extract(string backupPath, string databaseTarget, string artworkTarget, long maxBytes, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(backupPath);
        var expected = ReadChecksums(zip);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var artworkRoot = Path.GetFullPath(artworkTarget) + Path.DirectorySeparatorChar;
        long written = 0;
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            string destination;
            if (entry.FullName == DatabaseName)
            {
                destination = databaseTarget;
            }
            else if (entry.FullName.StartsWith(ArtworkPrefix, StringComparison.Ordinal) && entry.Name.Length > 0)
            {
                destination = Path.GetFullPath(Path.Combine(artworkTarget, entry.FullName[ArtworkPrefix.Length..]));
                if (!destination.StartsWith(artworkRoot, StringComparison.Ordinal))
                {
                    throw new BackupException("This backup contains an unsafe file path and was not restored.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            }
            else
            {
                continue;
            }

            var hash = CopyLimited(entry, destination, ref written, maxBytes);
            seen.Add(entry.FullName);
            if (expected is not null && expected.TryGetValue(entry.FullName, out var wanted)
                && !string.Equals(wanted, hash, StringComparison.OrdinalIgnoreCase))
            {
                throw new BackupException("This backup is damaged (a file does not match its checksum) and was not restored.");
            }
        }

        if (expected is not null && expected.Keys.Any(name => !seen.Contains(name)))
        {
            throw new BackupException("This backup is incomplete (a file is missing) and was not restored.");
        }
    }

    /// <summary>Copies one entry to disk while counting what is really written, and returns its SHA-256.</summary>
    private static string CopyLimited(ZipArchiveEntry entry, string destination, ref long written, long maxBytes)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var source = entry.Open();
        using var target = File.Create(destination);
        var buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            written += read;
            if (written > maxBytes)
            {
                throw new BackupException("This backup unpacks to far more data than expected and was not restored.");
            }

            hasher.AppendData(buffer, 0, read);
            target.Write(buffer, 0, read);
        }

        return Convert.ToHexString(hasher.GetHashAndReset());
    }

    /// <summary>The checksums a backup carries, or null for older backups made before they were added.</summary>
    private static Dictionary<string, string>? ReadChecksums(ZipArchive zip)
    {
        if (zip.GetEntry(ChecksumsName) is not { } entry)
        {
            return null;
        }

        try
        {
            using var stream = entry.Open();
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
        }
        catch (JsonException ex)
        {
            throw new BackupException("This backup is damaged and was not restored.", ex);
        }
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }

    private static void CheckDatabase(string path)
    {
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var integrity = connection.CreateCommand();
            integrity.CommandText = "PRAGMA integrity_check";
            if (!string.Equals(integrity.ExecuteScalar() as string, "ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new BackupException("The library inside this backup is damaged and was not restored.");
            }

            using var tables = connection.CreateCommand();
            tables.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Games'";
            if (Convert.ToInt32(tables.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 0)
            {
                throw new BackupException("The library inside this backup is not a URAR library.");
            }
        }
        catch (SqliteException ex)
        {
            throw new BackupException("The library inside this backup cannot be opened and was not restored.", ex);
        }
    }

    private static async Task<string> CopyCurrentAsync(string databasePath, string safetyDirectory, CancellationToken ct)
    {
        Directory.CreateDirectory(safetyDirectory);
        var path = Path.Combine(safetyDirectory, $"library-before-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss}.db");
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"VACUUM INTO '{path.Replace("'", "''", StringComparison.Ordinal)}'";
        await command.ExecuteNonQueryAsync(ct);
        return path;
    }

    private static void SwapArtwork(string stagedArtwork, string artworkDirectory)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(artworkDirectory))!;
        var name = Path.GetFileName(artworkDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        foreach (var old in Directory.GetDirectories(parent, name + ".before-restore-*"))
        {
            try
            {
                Directory.Delete(old, recursive: true);
            }
            catch (IOException)
            {
                // Kept if it cannot be removed.
            }
        }

        if (Directory.Exists(artworkDirectory))
        {
            Directory.Move(artworkDirectory, Path.Combine(parent, $"{name}.before-restore-{DateTime.UtcNow:yyyyMMdd-HHmmss}"));
        }

        Directory.Move(stagedArtwork, artworkDirectory);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Left behind in the temp folder; harmless.
        }
    }
}
