# Changelog

All notable changes to URAR are written here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.1.0-alpha.3] - 2026-12-22

The third alpha: a Removed list, safer IGDB keys, and tidier cards and Settings. Back up your library from Settings before updating.

### Added
- **Removed** in the library sidebar lists removed games whose folder is gone, with a Restore option for each one. Restore removed games in Settings still brings every removed game back at once.
- **Remove key** for IGDB in Settings deletes your saved key.

### Changed
- A new IGDB key is checked before it replaces the saved one, and the wording now says plainly what is sent where.
- Settings is regrouped: backup, restore and clearing, then data and logs, with more space between them.
- Game cards keep a steady border when selected, and covers and screenshots round their top corners inside the border.
- Avalonia and the build actions are updated.

### Fixed
- Signing in to Steam no longer waits forever when Steam does not answer.
- Cards no longer shimmer or shift when you select them.

## [0.1.0-alpha.2] - 2026-12-20

The second alpha: reliability, and play history that is never lost. Back up your library from Settings before updating.

### Changed
- **Removing a game keeps its history.** Play time and sessions stay in Statistics. Restore removed games in Settings brings a game back, and a scan does not add a removed game again. Clear library works the same way.
- **Statistics** count hidden and removed games in the history. Days follow your local midnight, the page updates when a game ends, and a failed load shows a message with Try again. Games played in a week, month or year counts only games with a recorded session in it.
- **Backups** are checked more strictly: every file must be listed in the checksums and none may appear twice. A restore that is cut short is undone at the next start, and a failed restore says honestly what state your library is in.

### Added
- **Clear statistics** in Settings resets play time, launches and sessions for every game. It cannot be undone.

### Fixed
- A session is saved every minute while a game runs, so a crash or power cut loses at most a minute. Saving a session, and resetting play time, are all or nothing.
- Fetching details or editing a game no longer overwrites play time, favourites or status changed while it was open.
- Undo after a metadata fetch puts back exactly what was changed.
- Downloading new artwork no longer deletes the old files first. Unused artwork is cleaned up at startup.
- A slow or unreachable metadata source now says so instead of hanging.
- Search waits for you to stop typing, and tag filters ignore capital letters.

## [0.1.0-alpha.1] - 2026-12-17

The first alpha. It is for testing: expect rough edges, and back up your library from Settings before updating.

### Added
- **Library:** finds games from Steam, Epic Games, GOG and folders you choose. Grid and list views, search, filters and sorting. Your game files are never changed.
- **Play time:** start a game from URAR and every session is timed, even when a launcher opens first. Only sessions of a minute or more are shown and counted.
- **Statistics:** hours by week, month or year, a genre breakdown, a comparison with the previous period, and click-through to the games behind each bar.
- **Game details:** covers, genres, developers and dates from Steam and GOG, and from IGDB if you add your own free key. Games without a cover show a placeholder.
- **Backup and restore:** one `.urar` file holds your library and artwork, with a checksum for every file.
- **Themes:** Carbon, Pitch OLED, Graphite and Light.
- **Local first:** no account and no tracking. Keys you add are stored encrypted for your Windows user.
- **Safety nets:** automatic database upgrades with a copy made first, a log file, a friendly error window, and cancel for the folder scan.
- A Windows installer and a zip, both built by the release workflow.
