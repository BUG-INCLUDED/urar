namespace Urar.Desktop.Services;

public interface IFolderPicker
{
    /// <summary>Opens the system folder dialog. Returns null when the user cancels.</summary>
    Task<string?> PickAsync();
}
