using Urar.Domain.Sessions;

namespace Urar.Domain.Games;

public class Game
{
    /// <summary>Names of fields the user can override. Overridden fields survive a metadata refresh.</summary>
    public static class Fields
    {
        public const string Name = nameof(Name);
        public const string Developer = nameof(Developer);
        public const string Publisher = nameof(Publisher);
        public const string Description = nameof(Description);
        public const string ReleaseDate = nameof(ReleaseDate);
        public const string Genres = nameof(Genres);
        public const string Series = nameof(Series);
        public const string Franchise = nameof(Franchise);
        public const string Cover = nameof(Cover);
        public const string Hero = nameof(Hero);
        public const string Logo = nameof(Logo);
        public const string Screenshots = nameof(Screenshots);
    }

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Developer { get; set; }
    public string? Publisher { get; set; }
    public string? Description { get; set; }
    public DateOnly? ReleaseDate { get; set; }
    public List<string> Genres { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public string? Series { get; set; }
    public string? Franchise { get; set; }

    public SourceStore SourceStore { get; set; } = SourceStore.Manual;
    public string? SourceId { get; set; }

    public MetadataSourceKind MetadataSource { get; set; } = MetadataSourceKind.None;
    public string? MetadataExternalId { get; set; }
    public List<string> OverriddenFields { get; set; } = [];

    /// <summary>"Field=sourceId": the user chose which source answers this field. Survives a refresh.</summary>
    public List<string> FieldPins { get; set; } = [];

    /// <summary>"Field=sourceId": which source each field's current value came from.</summary>
    public List<string> FieldSources { get; set; } = [];

    public string? InstallPath { get; set; }
    public string? ExecutablePath { get; set; }
    public string? LaunchArguments { get; set; }
    public bool IsInstalled { get; set; }

    /// <summary>True when the install folder or drive is gone. The game is kept, never deleted.</summary>
    public bool IsMissing { get; set; }

    public bool IsFavorite { get; set; }

    /// <summary>Kept in the library but out of the way. Shown only in the Hidden collection.</summary>
    public bool IsHidden { get; set; }

    /// <summary>
    /// The user removed a scanned game. The row stays so the next scan does not add it back;
    /// "Restore removed games" in Settings brings these back.
    /// </summary>
    public bool IsRemoved { get; set; }

    /// <summary>The scan was not sure which program starts this game and the user has not confirmed one.</summary>
    public bool NeedsExecutableCheck { get; set; }
    public PlayStatus Status { get; set; } = PlayStatus.None;

    public string? CoverPath { get; set; }
    public string? HeroPath { get; set; }
    public string? LogoPath { get; set; }
    public string? BackgroundPath { get; set; }
    public List<string> ScreenshotPaths { get; set; } = [];

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastPlayedAtUtc { get; set; }
    public TimeSpan TotalPlaytime { get; set; }
    public int LaunchCount { get; set; }

    public bool IsOverridden(string field) => OverriddenFields.Contains(field);

    /// <summary>Call when the user edits a field by hand.</summary>
    public void MarkOverridden(string field)
    {
        if (!IsOverridden(field))
        {
            OverriddenFields.Add(field);
        }
    }

    /// <summary>Forgets that the user edited these fields, so a provider may fill them again.</summary>
    public void ReleaseOverrides(params string[] fields) => OverriddenFields.RemoveAll(f => Array.IndexOf(fields, f) >= 0);

    public string? PinnedSource(string field) => Lookup(FieldPins, field);

    public string? SourceOf(string field) => Lookup(FieldSources, field);

    /// <summary>Makes a field come from one source whenever that source has an answer. Null goes back to automatic.</summary>
    public void PinField(string field, string? sourceId) => Store(FieldPins, field, sourceId);

    public void SetFieldSources(IReadOnlyDictionary<string, string> sources)
    {
        FieldSources = [.. sources.Select(kv => $"{kv.Key}={kv.Value}")];
    }

    private static string? Lookup(List<string> list, string field)
    {
        var prefix = field + "=";
        var hit = list.FirstOrDefault(e => e.StartsWith(prefix, StringComparison.Ordinal));
        return hit?[prefix.Length..];
    }

    private static void Store(List<string> list, string field, string? value)
    {
        var prefix = field + "=";
        list.RemoveAll(e => e.StartsWith(prefix, StringComparison.Ordinal));
        if (!string.IsNullOrEmpty(value))
        {
            list.Add(prefix + value);
        }
    }

    /// <summary>Fills fields from a provider. Fields the user overrode are left alone.</summary>
    public void ApplyMetadata(GameMetadata m)
    {
        if (!IsOverridden(Fields.Name) && !string.IsNullOrWhiteSpace(m.Name)) Name = m.Name;
        if (!IsOverridden(Fields.Developer) && m.Developer is not null) Developer = m.Developer;
        if (!IsOverridden(Fields.Publisher) && m.Publisher is not null) Publisher = m.Publisher;
        if (!IsOverridden(Fields.Description) && m.Description is not null) Description = m.Description;
        if (!IsOverridden(Fields.ReleaseDate) && m.ReleaseDate is not null) ReleaseDate = m.ReleaseDate;
        if (!IsOverridden(Fields.Genres) && m.Genres is not null) Genres = [.. m.Genres];
        if (!IsOverridden(Fields.Series) && m.Series is not null) Series = m.Series;
        if (!IsOverridden(Fields.Franchise) && m.Franchise is not null) Franchise = m.Franchise;

        MetadataSource = m.Source;
        MetadataExternalId = m.ExternalId;
    }

    /// <summary>
    /// Applies the user's hand edits. Every field that actually changed is marked as an
    /// override so a later metadata refresh leaves it alone. Tags are the user's own and are not overrides.
    /// </summary>
    public void ApplyEdit(GameEdit edit)
    {
        var name = edit.Name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            throw new ArgumentException("A game needs a name.", nameof(edit));
        }

        if (name != Name) { Name = name; MarkOverridden(Fields.Name); }

        var developer = Clean(edit.Developer);
        if (developer != Developer) { Developer = developer; MarkOverridden(Fields.Developer); }

        var publisher = Clean(edit.Publisher);
        if (publisher != Publisher) { Publisher = publisher; MarkOverridden(Fields.Publisher); }

        var description = Clean(edit.Description);
        if (description != Description) { Description = description; MarkOverridden(Fields.Description); }

        if (edit.ReleaseDate != ReleaseDate) { ReleaseDate = edit.ReleaseDate; MarkOverridden(Fields.ReleaseDate); }

        var genres = CleanList(edit.Genres);
        if (!genres.SequenceEqual(Genres)) { Genres = genres; MarkOverridden(Fields.Genres); }

        var series = Clean(edit.Series);
        if (series != Series) { Series = series; MarkOverridden(Fields.Series); }

        var franchise = Clean(edit.Franchise);
        if (franchise != Franchise) { Franchise = franchise; MarkOverridden(Fields.Franchise); }

        Tags = CleanList(edit.Tags);
    }

    /// <summary>Applies artwork the user picked by hand. Changed kinds are marked as overrides.</summary>
    public void ApplyArtwork(string? cover, string? hero, string? logo, IReadOnlyList<string> screenshots)
    {
        if (cover != CoverPath) { CoverPath = cover; MarkOverridden(Fields.Cover); }
        if (hero != HeroPath) { HeroPath = hero; MarkOverridden(Fields.Hero); }
        if (logo != LogoPath) { LogoPath = logo; MarkOverridden(Fields.Logo); }
        if (!screenshots.SequenceEqual(ScreenshotPaths)) { ScreenshotPaths = [.. screenshots]; MarkOverridden(Fields.Screenshots); }
    }

    /// <summary>Stores artwork a provider supplied. Kinds the user set by hand are not passed in.</summary>
    public void ApplyFetchedArtwork(string? cover, string? hero, string? logo = null)
    {
        if (!IsOverridden(Fields.Logo) && logo is not null) LogoPath = logo;
        if (!IsOverridden(Fields.Cover) && cover is not null) CoverPath = cover;
        if (!IsOverridden(Fields.Hero) && hero is not null) HeroPath = hero;
    }

    /// <summary>Stores screenshots a provider supplied, unless the user chose their own.</summary>
    public void ApplyFetchedScreenshots(IReadOnlyList<string> screenshots)
    {
        if (!IsOverridden(Fields.Screenshots) && screenshots.Count > 0)
        {
            ScreenshotPaths = [.. screenshots];
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<string> CleanList(IEnumerable<string> values) =>
        values.Select(v => v.Trim()).Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>A copy of the details and artwork a fetch can change.</summary>
    public MetadataState CaptureMetadata() => new(
        Name, Developer, Publisher, Description, ReleaseDate, [.. Genres], Series, Franchise,
        MetadataSource, MetadataExternalId, [.. FieldSources], CoverPath, HeroPath, LogoPath, [.. ScreenshotPaths]);

    /// <summary>
    /// Puts back what a fetch changed. A field returns to its old value only while it still holds what the fetch
    /// wrote, so edits made afterwards are kept. An artwork path returns only if its old file still exists.
    /// Nothing outside the fetched details is touched.
    /// </summary>
    public void RevertMetadata(MetadataState before, MetadataState after, Func<string, bool> fileExists)
    {
        static bool Same<T>(T a, T b) => EqualityComparer<T>.Default.Equals(a, b);
        static bool SameList(IReadOnlyList<string> a, IReadOnlyList<string> b) => a.SequenceEqual(b);

        if (Same(Name, after.Name)) Name = before.Name;
        if (Same(Developer, after.Developer)) Developer = before.Developer;
        if (Same(Publisher, after.Publisher)) Publisher = before.Publisher;
        if (Same(Description, after.Description)) Description = before.Description;
        if (Same(ReleaseDate, after.ReleaseDate)) ReleaseDate = before.ReleaseDate;
        if (SameList(Genres, after.Genres)) Genres = [.. before.Genres];
        if (Same(Series, after.Series)) Series = before.Series;
        if (Same(Franchise, after.Franchise)) Franchise = before.Franchise;
        if (Same(MetadataSource, after.MetadataSource)) MetadataSource = before.MetadataSource;
        if (Same(MetadataExternalId, after.MetadataExternalId)) MetadataExternalId = before.MetadataExternalId;
        if (SameList(FieldSources, after.FieldSources)) FieldSources = [.. before.FieldSources];

        if (Same(CoverPath, after.CoverPath) && Usable(before.CoverPath)) CoverPath = before.CoverPath;
        if (Same(HeroPath, after.HeroPath) && Usable(before.HeroPath)) HeroPath = before.HeroPath;
        if (Same(LogoPath, after.LogoPath) && Usable(before.LogoPath)) LogoPath = before.LogoPath;
        if (SameList(ScreenshotPaths, after.ScreenshotPaths) && before.ScreenshotPaths.All(Usable)) ScreenshotPaths = [.. before.ScreenshotPaths];

        bool Usable(string? path) => path is null || fileExists(path);
    }

    /// <summary>Clears play time, launch count and last played date.</summary>
    public void ResetPlaytime()
    {
        TotalPlaytime = TimeSpan.Zero;
        LaunchCount = 0;
        LastPlayedAtUtc = null;
    }

    /// <summary>Adds a finished session to the game's totals.</summary>
    public void RecordSession(PlaySession session)
    {
        if (session.EndedAtUtc is null)
        {
            throw new InvalidOperationException("The session has not ended.");
        }

        TotalPlaytime += session.Duration;
        LaunchCount++;
        if (LastPlayedAtUtc is null || session.EndedAtUtc > LastPlayedAtUtc)
        {
            LastPlayedAtUtc = session.EndedAtUtc;
        }
    }
}
