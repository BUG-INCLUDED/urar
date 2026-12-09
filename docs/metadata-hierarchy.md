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
