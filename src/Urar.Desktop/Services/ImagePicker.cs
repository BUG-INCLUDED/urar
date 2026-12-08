using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Urar.Desktop.Services;

public sealed class ImagePicker : IImagePicker
{
    public async Task<IReadOnlyList<string>> PickAsync(bool allowMultiple)
    {
        var window = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window is null)
        {
            return [];
        }

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose an image",
            AllowMultiple = allowMultiple,
            FileTypeFilter = [FilePickerFileTypes.ImageAll],
        });

        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }
}
