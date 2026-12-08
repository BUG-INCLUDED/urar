namespace Urar.Desktop.Services;

public interface IImagePicker
{
    /// <summary>Opens the system file dialog. Returns nothing when the user cancels.</summary>
    Task<IReadOnlyList<string>> PickAsync(bool allowMultiple);
}
