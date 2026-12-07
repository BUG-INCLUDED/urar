namespace Urar.Application.Games;

public enum LibraryFilter { All, Installed, Favorites, Playing, Completed, Backlog, Missing }

public enum LibrarySort { Name, RecentlyPlayed, RecentlyAdded, Playtime }

public sealed record GameQuery(
    string? Text = null,
    LibraryFilter Filter = LibraryFilter.All,
    LibrarySort Sort = LibrarySort.Name);
