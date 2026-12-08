namespace Urar.Application.Games;

public enum LibraryFilter { All, Installed, Favorites, Playing, Completed, Backlog, Missing }

public enum LibrarySort { Name, RecentlyPlayed, RecentlyAdded, Playtime }

public sealed record GameQuery(
    string? Text = null,
    LibraryFilter Filter = LibraryFilter.All,
    LibrarySort Sort = LibrarySort.Name,
    string? Tag = null);

public sealed record LibraryCounts(int All, int Installed, int Favorites, int Playing, int Completed, int Backlog, int Missing);

public sealed record TagCount(string Tag, int Count);
