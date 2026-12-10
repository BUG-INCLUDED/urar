# Where a game's details come from

When two sources disagree, the one higher in each list wins. Anything you edit by hand is never replaced.

## The principle: identify first, then merge per field

1. **Identify the game.** The folder, the executable and any store file only give hints: a name and sometimes a store ID. The engine turns the hint into one canonical identity, a record of the game's IDs in each catalog (Steam, GOG, Wikidata, and IGDB when a key exists). It searches catalogs by name, and uses Wikidata to link IDs of the same game across catalogs. A match is accepted only when it is clear (same name, and release year or developer agree). An unclear game waits for the user to pick the match.
2. **Fill each field from the best source for that field.** The store a game was installed from is never a factor. Priority is set per field, for example description from Steam, then GOG, then IGDB; genres from Wikidata, then the stores' official genres; cover from SteamGridDB, then the stores. An empty field falls through to the next source. The user's edit always wins.
3. The identity, the source of each field and each source's raw answer are stored, so changing priorities re-merges without new searching.

Keyless sources are the default. Sources that need a key (IGDB, SteamGridDB) only run when the user has added one.

## Genres

Steam user tags are ignored. Source genres, themes and keywords are mapped onto a small URAR vocabulary; anything unmapped is dropped. A genre from a lower-trust source is kept only if a second source agrees.

## Name

1. Your edit in the metadata editor (kept as an override).
2. The store's own name for the game (Steam, Epic, GOG). Planned.
3. A confident online match (IGDB). Planned.
4. The folder name, cleaned up (`AshenRoad` becomes "Ashen Road"). Skipped when it says nothing, such as `Game`, `bin`, `Content` or a version number.
5. The product name stored inside the executable. Skipped for engine names like Unity and Unreal Engine.
6. The executable's file name, without suffixes like `-Win64-Shipping`.

## Developer

1. Your edit.
2. Online match (IGDB). Planned.
3. The company stored inside the executable, without "Inc." and the like. Skipped for engine makers (Epic Games, Unity Technologies, Microsoft).

## Which program starts the game

1. Your choice ("Choose executable").
2. The store's launch command. Planned.
3. An executable named like the folder.
4. The only real executable found.
5. The largest real executable, flagged "check launch program" so you can confirm it.

Installers, uninstallers, redistributables and crash handlers are never candidates.

## IGDB (chunk 4)

- Needs the user's own free Twitch developer key (Client ID and secret). It is saved in `igdb-key.json` in URAR's data folder, never in the repo, and without it the app works exactly as before.
- Automatic matching only accepts a clear match: the same name once punctuation, case and a leading "The" are ignored, or the same name plus edition words ("Definitive Edition", "GOTY"). Sequels ("Hades II", "Doom 3") and spin-offs are never accepted by themselves. An unsure game is left alone and can be matched by hand from the ••• menu (Match game…).
- A fetch never replaces a field the user edited, and never replaces a cover or hero image the user picked. Downloaded pictures are stored as `cover-fetched-*` and `hero-fetched-*`; only the previous download of that kind is replaced.
- IGDB has no logo artwork. Logos are planned for SteamGridDB.
- "Fetch information" never replaces your edits. "Match game…" is the deliberate override: when the game has hand-edited details it asks first, then replaces only the fields (and the cover and hero) the chosen match has a value for.
- Matching treats a roman numeral after the first word as a number ("Diablo IV" equals "Diablo 4"), and retries once with folder leftovers removed ("(GOG)", "[x64]", "v1.2.3", "Build 4411").
- Up to five screenshots per game are downloaded and kept as `screenshot-fetched-<n>-*`, unless the user chose their own. Keyless screenshot sources (Steam Store, GOG) come with the keyless sources step.


## Merge order (Best quality preset)

| Detail | Order |
| --- | --- |
| Title, description, release date, series, franchise | IGDB, Steam, GOG |
| Developer, publisher | Steam, IGDB, GOG |
| Genres | IGDB, GOG, Steam |
| Cover, screenshots | Steam, GOG, IGDB |
| Banner, logo | Steam, IGDB, GOG |

A source with no value for a detail is skipped. A per-game pick comes first, then the preset or custom choice, then this order.
