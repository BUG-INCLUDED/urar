# Changelog

All notable changes to URAR are written here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- Backup and restore of the library as a `.urar` file, with a checksum for every file and a limit on how much a restore may write.
- Automatic upgrades of the library database, with a copy made first.
- A log file, a friendly error window, and cancel for the folder scan.
- Keys are stored encrypted for the signed-in Windows user.
- Automatic builds, tests and security scans on GitHub.

### Changed
- Discover is removed for now and may come back later.
- Epic Games is read from installed games only, with no web calls.
- Games shorter than a minute no longer add play time.

### Fixed
- Time for games started through Steam is now counted after the launcher hands over to the game.
