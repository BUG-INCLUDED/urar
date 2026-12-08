using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Urar.Desktop.Services;

public sealed class ExecutablePicker : IExecutablePicker
{
    public async Task<string?> PickAsync(string? startFolder)
    {
        var window = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window is null)
        {
            return null;
        }

        var options = new FilePickerOpenOptions
        {
            Title = "Choose the program that starts the game",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Programs") { Patterns = ["*.exe"] }],
        };

        if (startFolder is not null && Directory.Exists(startFolder))
        {
            options.SuggestedStartLocation = await window.StorageProvider.TryGetFolderFromPathAsync(startFolder);
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(options);
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
}
