namespace Urar.Desktop.Services;

/// <summary>Asks where a backup goes, or which backup to restore.</summary>
public interface IBackupPicker
{
    /// <summary>The file to write the backup to, or null when cancelled.</summary>
    Task<string?> PickSaveAsync(string suggestedName);

    /// <summary>The backup file to restore, or null when cancelled.</summary>
    Task<string?> PickOpenAsync();
}
