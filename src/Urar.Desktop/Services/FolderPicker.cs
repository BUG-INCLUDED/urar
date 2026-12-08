using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Urar.Desktop.Services;

public sealed class FolderPicker : IFolderPicker
{
    public async Task<string?> PickAsync()
    {
        var window = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window is null)
        {
            return null;
        }

        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose a folder that holds your games",
            AllowMultiple = false,
        });

        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }
}
