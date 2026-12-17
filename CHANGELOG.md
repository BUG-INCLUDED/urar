# Changelog

All notable changes to URAR are written here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- Backup and restore of the library as a `.urar` file, with a checksum for every file and a limit on how much a restore may write.
- Automatic upgrades of the library database, with a copy made first.
- A log file, a friendly error window, and cancel for the folder scan.
- Keys are stored encrypted for the signed-in Windows user.
- Automatic builds, tests and security scans on GitHub, and a workflow that builds the Windows zip for a release.

### Changed
- A logo (the Tifinagh letters as rings), the app and installer icons, and a GitHub social preview image.
- One button style everywhere, muted colours in Statistics, and one font (Inter) with tabular figures for numbers.
- One type scale (five sizes, two weights) and one spacing grid across the whole app.
- Settings, Maintenance now has links to the data and log folders, the source code and the licences.
- Discover is removed for now and may come back later.
- Epic Games is read from installed games only, with no web calls.
- Every play session is saved; only sessions of a minute or more are shown and counted.
- Playing means played in the last 30 days and Abandoned means untouched for 90 days, with no minimum play time.
- The Library draws only the games on screen, so large collections stay smooth.
- Games with a missing or damaged cover show a placeholder that follows the theme.
- Clicking the open game again closes its details, like the X. The Fetch information button is gone from the details panel; it is still in the ••• menu.

### Fixed
- Play time now updates as soon as a game closes.
- Time for games started through Steam is now counted after the launcher hands over to the game.
