# Where a game's details come from

When two sources disagree, the one higher in each list wins. Anything you edit by hand is never replaced.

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
