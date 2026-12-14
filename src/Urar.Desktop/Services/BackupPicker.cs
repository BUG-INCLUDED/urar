using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Urar.Data;

namespace Urar.Desktop.Services;

public sealed class BackupPicker : IBackupPicker
{
    private static readonly FilePickerFileType Type = new("URAR backup") { Patterns = ["*" + LibraryBackup.Extension] };

    private static Avalonia.Controls.Window? Window =>
        (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public async Task<string?> PickSaveAsync(string suggestedName)
    {
        if (Window is not { } window)
        {
            return null;
        }

        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Back up your library",
            SuggestedFileName = suggestedName,
            DefaultExtension = LibraryBackup.Extension.TrimStart('.'),
            FileTypeChoices = [Type],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickOpenAsync()
    {
        if (Window is not { } window)
        {
            return null;
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a URAR backup",
            AllowMultiple = false,
            FileTypeFilter = [Type],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
}
