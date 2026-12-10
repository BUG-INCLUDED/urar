namespace Urar.Application.Metadata;

/// <summary>
/// URAR's own short list of genres. Every source's genre names are translated into these, and
/// names that are not on the list are dropped, so a library does not end up with 300 near-duplicates.
/// </summary>
public static class GenreVocabulary
{
    private static readonly Dictionary<string, string> Synonyms = Build();

    public static IReadOnlyCollection<string> Terms { get; } = Synonyms.Values.Distinct().Order().ToList();

    /// <summary>The URAR genre for a source's genre name, or null when it is not one URAR keeps.</summary>
    public static string? Map(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return Synonyms.TryGetValue(Key(name), out var term) ? term : null;
    }

    public static IReadOnlyList<string> MapAll(IEnumerable<string>? names) =>
        names is null
            ? []
            : names.Select(Map).Where(t => t is not null).Select(t => t!).Distinct().ToList();

    private static string Key(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static Dictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>();
        void Add(string term, params string[] names)
        {
            map[Key(term)] = term;
            foreach (var n in names)
            {
                map[Key(n)] = term;
            }
        }

        Add("Action", "Action-Adventure");
        Add("Adventure", "Point-and-click", "Visual Novel Adventure");
        Add("RPG", "Role-playing", "Role-playing (RPG)", "Role Playing", "Action RPG", "JRPG");
        Add("Strategy", "Real Time Strategy (RTS)", "RTS", "Real-time strategy", "Grand Strategy", "4X");
        Add("Turn-based strategy", "Turn-based strategy (TBS)", "Turn Based Strategy", "Turn-based");
        Add("Tactical", "Tactics");
        Add("Simulation", "Simulator", "Management");
        Add("Sports", "Sport", "Sports Game");
        Add("Racing", "Driving");
        Add("Shooter", "First-Person Shooter", "FPS", "Third-Person Shooter", "Shoot 'em up");
        Add("Platformer", "Platform", "Platformer");
        Add("Puzzle");
        Add("Fighting", "Fighting game", "Beat 'em up");
        Add("Hack and slash", "Hack and Slash/Beat 'em up");
        Add("Roguelike", "Roguelite", "Rogue-like", "Rogue-lite");
        Add("Metroidvania");
        Add("Souls-like", "Soulslike");
        Add("Survival");
        Add("Horror", "Survival Horror");
        Add("Stealth");
        Add("Open world", "Open World Game");
        Add("Sandbox");
        Add("City builder", "City Builder", "Building");
        Add("Tower defense", "Tower Defence");
        Add("Card & board", "Card & Board Game", "Card Game", "Board Game", "Card and Board Game");
        Add("Visual novel");
        Add("Music & rhythm", "Music", "Rhythm");
        Add("Party", "Party Game", "Casual");
        Add("Indie");
        Add("Arcade");
        Add("Story-rich", "Narrative", "Interactive Fiction");
        Add("Educational", "Education");
        Add("MOBA");
        Add("Massively multiplayer", "Massively Multiplayer", "MMO", "MMORPG");
        Add("Co-op", "Co-op Campaign", "Cooperative");
        Add("Fantasy");
        Add("Sci-fi", "Science Fiction", "Sci Fi");
        Add("Historical", "History");
        Add("Mystery", "Detective");
        Add("Thriller");
        Add("Comedy", "Humor");
        Add("Warfare", "War");
        Add("Space");
        Add("Life sim", "Life Sim", "Dating Sim");
        Add("Farming", "Farming Sim");
        Add("Crafting", "Crafting & Building");
        Add("Exploration");
        Add("Pixel graphics", "Pixel Art");
        return map;
    }
}
