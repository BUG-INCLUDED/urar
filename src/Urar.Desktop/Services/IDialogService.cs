using Urar.Application.Metadata;

namespace Urar.Desktop.Services;

public interface IDialogService
{
    /// <summary>Asks a yes or no question. Returns true when the user confirms.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    /// <summary>Lets the user search the metadata source and choose the right game. Null when cancelled.</summary>
    Task<MetadataMatch?> PickMatchAsync(string gameName, Func<string, Task<IReadOnlyList<MetadataMatch>>> search);

    /// <summary>
    /// Steps through games that were not recognised, one page each. The user picks a match or skips.
    /// Each chosen match is applied straight away. Returns how many games were matched.
    /// </summary>
    Task<int> ReviewMatchesAsync(
        IReadOnlyList<ReviewItem> items,
        Func<string, Task<IReadOnlyList<MetadataMatch>>> search,
        Func<Guid, MetadataMatch, Task> apply);
}

public sealed record ReviewItem(Guid Id, string Name, string? Folder);
