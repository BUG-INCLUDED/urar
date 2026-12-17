# Changelog

All notable changes to URAR are written here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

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
