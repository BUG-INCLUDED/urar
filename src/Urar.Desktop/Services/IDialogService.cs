using Urar.Application.Metadata;

namespace Urar.Desktop.Services;

public interface IDialogService
{
    /// <summary>Asks a yes or no question. Returns true when the user confirms.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    /// <summary>Lets the user search the metadata source and choose the right game. Null when cancelled.</summary>
    Task<MetadataMatch?> PickMatchAsync(string gameName, Func<string, Task<IReadOnlyList<MetadataMatch>>> search);
}
