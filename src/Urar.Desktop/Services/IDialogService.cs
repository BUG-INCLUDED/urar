using Urar.Application.Metadata;

namespace Urar.Desktop.Services;

public interface IDialogService
{
    /// <summary>Asks a yes or no question. Returns true when the user confirms.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    /// <summary>Opens the window for choosing which information sources are on and which one wins each detail.</summary>
    Task ShowSourcesAsync();

    /// <summary>Opens a game's side-by-side information from every source, where one is picked per detail.</summary>
    Task ShowInformationAsync(Guid gameId);

    /// <summary>Lets the user search the metadata source and choose the right game. Null when cancelled.</summary>
    Task<MatchPick?> PickMatchAsync(
        string gameName,
        IReadOnlyList<(string Id, string Name)> sources,
        Func<string, string, Task<IReadOnlyList<MetadataMatch>>> search);

    /// <summary>
    /// Steps through games that were not recognised, one page each. The user picks a match or skips.
    /// Each chosen match is applied straight away. Returns how many games were matched.
    /// </summary>
    Task<int> ReviewMatchesAsync(
        IReadOnlyList<ReviewItem> items,
        Func<string, Task<IReadOnlyList<MetadataMatch>>> search,
        Func<Guid, MetadataMatch, Task> apply);
}

/// <summary>The game the user chose, and the source it was chosen from.</summary>
public sealed record MatchPick(string SourceId, MetadataMatch Match);

public sealed record ReviewItem(Guid Id, string Name, string? Folder);
