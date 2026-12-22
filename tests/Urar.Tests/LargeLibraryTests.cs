using System.Diagnostics;
using Urar.Application.Games;
using Urar.Application.Statistics;
using Urar.Data;
using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Tests;

/// <summary>
/// A library far bigger than a normal one, generated here and never taken from a real library.
/// The limits are loose on purpose: they do not measure speed, they catch a change that makes
/// a big library take many times longer, such as work that grows with the square of the games.
/// </summary>
public sealed class LargeLibraryTests : IDisposable
{
    private const int GameCount = 5_000;
    private const int SessionsPerPlayedGame = 8;
    private static readonly TimeSpan QueryLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ScanLimit = TimeSpan.FromSeconds(30);
    private static readonly string[] Genres = ["Action", "RPG", "Strategy", "Puzzle", "Racing", "Platformer", "Shooter", "Simulation", "Horror", "Indie"];

    private readonly TestDbFactory _db = new();
    private readonly GameRepository _repo;
    private readonly List<Game> _games = [];

    public LargeLibraryTests() => _repo = new GameRepository(_db);

    public void Dispose() => _db.Dispose();

    private int Visible => _games.Count(g => !g.IsRemoved && !g.IsHidden);

    private async Task SeedAsync()
    {
        var rng = new Random(42);
        var now = DateTime.UtcNow;
        var sessions = new List<PlaySession>();

        for (var i = 0; i < GameCount; i++)
        {
            var game = new Game
            {
                Name = $"Game {i:D4}",
                Developer = $"Studio {i % 200}",
                Genres = [Genres[i % Genres.Length], Genres[(i + 3) % Genres.Length]],
                Tags = [$"tag-{i % 40}", $"tag-{i * 7 % 40}"],
                IsInstalled = i % 4 != 0,
                IsHidden = i % 50 == 0,
                IsRemoved = i % 100 is 1 or 4,
                IsFavorite = i % 25 == 0,
                CreatedAtUtc = now.AddDays(-rng.Next(0, 700)),
            };

            // One game in three has never been played.
            if (i % 3 != 0)
            {
                for (var s = 0; s < SessionsPerPlayedGame; s++)
                {
                    var start = now.AddDays(-rng.Next(0, 400)).AddMinutes(-rng.Next(0, 1440));
                    var session = PlaySession.Start(game.Id, start);
                    session.End(start.AddMinutes(1 + rng.Next(240)));
                    sessions.Add(session);

                    game.TotalPlaytime += session.Duration;
                    game.LaunchCount++;
                    if (game.LastPlayedAtUtc is null || session.EndedAtUtc > game.LastPlayedAtUtc)
                    {
                        game.LastPlayedAtUtc = session.EndedAtUtc;
                    }
                }
            }

            _games.Add(game);
        }

        await using var db = _db.CreateDbContext();
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        db.Games.AddRange(_games);
        db.PlaySessions.AddRange(sessions);
        await db.SaveChangesAsync();
    }

    private static async Task<T> TimedAsync<T>(string what, TimeSpan limit, Func<Task<T>> work)
    {
        var clock = Stopwatch.StartNew();
        var result = await work();
        clock.Stop();
        Assert.True(clock.Elapsed < limit, $"{what} took {clock.Elapsed.TotalMilliseconds:F0} ms, over the {limit.TotalMilliseconds:F0} ms limit.");
        return result;
    }

    [Fact]
    public async Task Listing_a_large_library_in_every_order_and_filter_stays_fast()
    {
        await SeedAsync();

        var everything = await TimedAsync("Listing every game", QueryLimit, () => _repo.ListAsync(new GameQuery()));
        Assert.Equal(Visible, everything.Count);

        foreach (var sort in Enum.GetValues<LibrarySort>())
        {
            var sorted = await TimedAsync($"Listing sorted by {sort}", QueryLimit, () => _repo.ListAsync(new GameQuery(Sort: sort)));
            Assert.Equal(Visible, sorted.Count);
        }

        foreach (var filter in new[] { LibraryFilter.Installed, LibraryFilter.Favorites, LibraryFilter.Playing, LibraryFilter.Backlog, LibraryFilter.Abandoned, LibraryFilter.NotInstalled, LibraryFilter.Hidden, LibraryFilter.Removed })
        {
            await TimedAsync($"Listing with the {filter} filter", QueryLimit, () => _repo.ListAsync(new GameQuery(Filter: filter)));
        }

        var favorites = await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Favorites));
        Assert.Equal(_games.Count(g => g.IsFavorite && !g.IsRemoved && !g.IsHidden), favorites.Count);
    }

    [Fact]
    public async Task Searching_and_filtering_by_tag_genre_and_developer_stay_fast()
    {
        await SeedAsync();

        var one = await TimedAsync("Searching by name", QueryLimit, () => _repo.ListAsync(new GameQuery(Text: "game 0042")));
        Assert.Equal("Game 0042", Assert.Single(one).Name);

        var byTag = await TimedAsync("Filtering by tag", QueryLimit, () => _repo.ListAsync(new GameQuery(Tag: "tag-5")));
        Assert.Equal(_games.Count(g => !g.IsRemoved && !g.IsHidden && g.Tags.Contains("tag-5")), byTag.Count);

        var byGenre = await TimedAsync("Filtering by genre", QueryLimit, () => _repo.ListAsync(new GameQuery(Genre: "RPG")));
        Assert.Equal(_games.Count(g => !g.IsRemoved && !g.IsHidden && g.Genres.Contains("RPG")), byGenre.Count);

        var byDeveloper = await TimedAsync("Filtering by developer", QueryLimit, () => _repo.ListAsync(new GameQuery(Developer: "Studio 7")));
        Assert.Equal(_games.Count(g => !g.IsRemoved && !g.IsHidden && g.Developer == "Studio 7"), byDeveloper.Count);
    }

    [Fact]
    public async Task The_sidebar_counts_for_a_large_library_are_right_and_fast()
    {
        await SeedAsync();

        var counts = await TimedAsync("Counting the collections", QueryLimit, () => _repo.GetCountsAsync());

        Assert.Equal(Visible, counts.All);
        Assert.Equal(_games.Count(g => g.IsHidden && !g.IsRemoved), counts.Hidden);
        Assert.Equal(_games.Count(g => g.IsRemoved && (!g.IsInstalled || g.IsMissing)), counts.Removed);
    }

    [Fact]
    public async Task Statistics_for_a_large_library_load_and_compute_fast_in_every_range()
    {
        await SeedAsync();
        var loader = new StatisticsLoader(_repo, new SessionStore(_db));

        var source = await TimedAsync("Loading the statistics data", QueryLimit, () => loader.LoadAsync());
        Assert.NotNull(source);
        Assert.Equal(_games.Count, source.Games.Count);

        var now = DateTime.UtcNow;
        foreach (var range in Enum.GetValues<StatsRange>())
        {
            var stats = await TimedAsync($"Computing statistics for {range}", QueryLimit,
                () => Task.FromResult(StatisticsCalculator.Compute(source.Games, source.Sessions, now, range, zone: TimeZoneInfo.Utc)));
            Assert.True(stats.Playtime > TimeSpan.Zero);
        }
    }

    [Fact]
    public async Task A_first_scan_of_thousands_of_folders_finishes_and_a_second_adds_nothing()
    {
        const int folders = 2_000;
        using var dir = new TempDir();
        for (var i = 0; i < folders; i++)
        {
            dir.Exe($@"Title{i:D4}\title{i:D4}.exe");
        }

        var locations = new ScanLocationRepository(_db);
        var scanner = new LibraryScanner(_repo, locations);
        await locations.AddAsync(dir.Path);

        var first = await TimedAsync("The first scan", ScanLimit, () => scanner.ScanAsync());
        var second = await TimedAsync("The second scan", ScanLimit, () => scanner.ScanAsync());

        Assert.Equal(folders, first.Added);
        Assert.Equal(0, second.Added);
        Assert.Equal(folders, await _repo.CountAsync());
    }
}
