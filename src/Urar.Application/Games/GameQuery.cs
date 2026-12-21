namespace Urar.Application.Games;

public enum LibraryFilter { All, Installed, Favorites, Playing, Completed, Backlog, Missing, Hidden, Abandoned, NotInstalled, Removed, RemovedNotInstalled }

public enum LibrarySort { Name, RecentlyPlayed, RecentlyAdded, Playtime }

public sealed record GameQuery(
    string? Text = null,
    LibraryFilter Filter = LibraryFilter.All,
    LibrarySort Sort = LibrarySort.Name,
    string? Tag = null,
    bool IncludeAll = false,
    string? Genre = null,
    string? Developer = null);

public sealed record LibraryCounts(int All, int Installed, int Favorites, int Playing, int Completed, int Backlog, int Missing, int Hidden, int Abandoned = 0, int NotInstalled = 0, int Removed = 0, int RemovedNotInstalled = 0);

public sealed record TagCount(string Tag, int Count);
