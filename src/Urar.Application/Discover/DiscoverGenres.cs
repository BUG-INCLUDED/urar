namespace Urar.Application.Discover;

/// <summary>
/// The genres Discover understands. Anything a source says that is not in this list is left out of the ranking.
/// </summary>
public static class DiscoverGenres
{
    public static readonly IReadOnlyList<string> All =
    [
        "Platformer", "Shooter (FPS & TPS)", "Fighting", "Beat 'em Up / Hack and Slash", "Stealth", "Battle Royale",
        "Action-Adventure", "Metroidvania", "Point-and-Click / Narrative Adventure", "Survival", "Survival Horror",
        "Action RPG (ARPG)", "Turn-Based RPG / JRPG", "Tactical RPG (TRPG)", "MMORPG", "Roguelike / Roguelite",
        "Real-Time Strategy (RTS)", "Turn-Based Strategy (TBS) & 4X", "MOBA (Multiplayer Online Battle Arena)",
        "Tower Defense", "Auto Battler (Auto Chess)", "Life Simulation", "Construction & Management Simulation (CMS)",
        "Vehicle Simulation", "Sandbox", "Logic & Physics Puzzle", "Hidden Object", "Rhythm & Music",
        "Party & Minigame", "Idle / Incremental", "Sports", "Racing (Arcade & Sim)",
        "Digital Card Game (CCG / Deckbuilder)", "Board & Party Tabletop",
    ];

    /// <summary>Words that mark a source's genre label as one of ours (lowercase, matched inside the label), and words that rule it out.</summary>
    private static readonly (string Genre, string[] Needles, string[] Excludes)[] Rules =
    [
        ("Platformer", ["platform"], []),
        ("Shooter (FPS & TPS)", ["shooter", "shoot 'em up", "shmup"], []),
        ("Fighting", ["fighting"], []),
        ("Beat 'em Up / Hack and Slash", ["beat 'em up", "beat em up", "hack and slash", "hack & slash"], []),
        ("Stealth", ["stealth"], []),
        ("Battle Royale", ["battle royale"], []),
        ("Action-Adventure", ["action-adventure", "action adventure"], []),
        ("Metroidvania", ["metroidvania"], []),
        ("Point-and-Click / Narrative Adventure", ["point-and-click", "point and click", "graphic adventure", "visual novel", "interactive fiction", "narrative"], []),
        ("Survival", ["survival"], ["survival horror"]),
        ("Survival Horror", ["survival horror"], []),
        ("Action RPG (ARPG)", ["action role-playing", "action rpg", "arpg"], []),
        ("Turn-Based RPG / JRPG", ["jrpg", "japanese role-playing", "turn-based role-playing", "turn-based rpg"], []),
        ("Tactical RPG (TRPG)", ["tactical role-playing", "tactical rpg", "strategy role-playing"], []),
        ("MMORPG", ["mmorpg", "massively multiplayer online role-playing"], []),
        ("Roguelike / Roguelite", ["roguelike", "roguelite", "rogue-like", "rogue-lite"], []),
        ("Real-Time Strategy (RTS)", ["real-time strategy", "rts"], []),
        ("Turn-Based Strategy (TBS) & 4X", ["turn-based strategy", "4x"], []),
        ("MOBA (Multiplayer Online Battle Arena)", ["moba", "multiplayer online battle arena"], []),
        ("Tower Defense", ["tower defense", "tower defence"], []),
        ("Auto Battler (Auto Chess)", ["auto battler", "auto chess"], []),
        ("Life Simulation", ["life simulation", "social simulation"], []),
        ("Construction & Management Simulation (CMS)", ["construction and management", "city-building", "city building", "business simulation", "management simulation"], []),
        ("Vehicle Simulation", ["vehicle simulation", "flight simulat", "driving simulat", "train simulat"], []),
        ("Sandbox", ["sandbox"], []),
        ("Logic & Physics Puzzle", ["puzzle"], []),
        ("Hidden Object", ["hidden object"], []),
        ("Rhythm & Music", ["rhythm", "music video game", "music game"], []),
        ("Party & Minigame", ["party game", "party video game", "minigame", "mini-game"], []),
        ("Idle / Incremental", ["idle", "incremental", "clicker"], []),
        ("Sports", ["sports"], []),
        ("Racing (Arcade & Sim)", ["racing"], []),
        ("Digital Card Game (CCG / Deckbuilder)", ["card game", "collectible card", "deck-building", "deckbuilder"], []),
        ("Board & Party Tabletop", ["board game", "tabletop"], []),
    ];

    /// <summary>The genres of ours that a set of source labels stand for. Labels outside the list are ignored.</summary>
    public static IReadOnlyList<string> Map(IEnumerable<string> labels)
    {
        var found = new List<string>();
        foreach (var raw in labels)
        {
            var label = raw.ToLowerInvariant();
            foreach (var (genre, needles, excludes) in Rules)
            {
                if (needles.Any(label.Contains) && !excludes.Any(label.Contains) && !found.Contains(genre))
                {
                    found.Add(genre);
                }
            }
        }

        return found;
    }

    /// <summary>Wikidata's English names for a genre of ours, for asking it for popular games in that genre.</summary>
    public static IReadOnlyList<string> WikidataLabels(string genre) => genre switch
    {
        "Platformer" => ["platform game"],
        "Shooter (FPS & TPS)" => ["first-person shooter", "third-person shooter", "shooter video game"],
        "Fighting" => ["fighting game"],
        "Beat 'em Up / Hack and Slash" => ["beat 'em up", "hack and slash"],
        "Stealth" => ["stealth video game"],
        "Battle Royale" => ["battle royale game"],
        "Action-Adventure" => ["action-adventure game"],
        "Metroidvania" => ["metroidvania"],
        "Point-and-Click / Narrative Adventure" => ["point-and-click adventure game", "graphic adventure game", "visual novel"],
        "Survival" => ["survival video game"],
        "Survival Horror" => ["survival horror"],
        "Action RPG (ARPG)" => ["action role-playing game"],
        "Turn-Based RPG / JRPG" => ["Japanese role-playing video game", "turn-based role-playing video game"],
        "Tactical RPG (TRPG)" => ["tactical role-playing game"],
        "MMORPG" => ["massively multiplayer online role-playing game"],
        "Roguelike / Roguelite" => ["roguelike", "roguelite"],
        "Real-Time Strategy (RTS)" => ["real-time strategy"],
        "Turn-Based Strategy (TBS) & 4X" => ["turn-based strategy", "4X"],
        "MOBA (Multiplayer Online Battle Arena)" => ["multiplayer online battle arena"],
        "Tower Defense" => ["tower defense"],
        "Auto Battler (Auto Chess)" => ["auto battler"],
        "Life Simulation" => ["life simulation game"],
        "Construction & Management Simulation (CMS)" => ["construction and management simulation", "city-building game"],
        "Vehicle Simulation" => ["vehicle simulation game", "flight simulator"],
        "Sandbox" => ["sandbox game"],
        "Logic & Physics Puzzle" => ["puzzle video game", "physics game"],
        "Hidden Object" => ["hidden object game"],
        "Rhythm & Music" => ["rhythm game", "music video game"],
        "Party & Minigame" => ["party video game"],
        "Idle / Incremental" => ["incremental game"],
        "Sports" => ["sports video game"],
        "Racing (Arcade & Sim)" => ["racing video game"],
        "Digital Card Game (CCG / Deckbuilder)" => ["digital collectible card game", "deck-building video game"],
        "Board & Party Tabletop" => ["board game adaptation"],
        _ => [],
    };
}
