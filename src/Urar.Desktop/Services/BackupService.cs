using Microsoft.EntityFrameworkCore;
using Urar.Data;

namespace Urar.Desktop.Services;

/// <summary>Backs up and restores the library using the app's own folders.</summary>
public sealed class BackupService(IDbContextFactory<UrarDbContext> factory)
{
    private static string Version => typeof(BackupService).Assembly.GetName().Version?.ToString(3) ?? "0";

    public Task<BackupInfo> CreateAsync(string path) =>
        LibraryBackup.CreateAsync(factory, ArtworkStore.DefaultDirectory, path, Version);

    public BackupInfo Peek(string path) => LibraryBackup.ReadInfo(path);

    public Task<RestoreResult> RestoreAsync(string path) =>
        LibraryBackup.RestoreAsync(path, UrarDatabase.DefaultDatabasePath, ArtworkStore.DefaultDirectory, UrarDatabase.DefaultBackupDirectory);
}
