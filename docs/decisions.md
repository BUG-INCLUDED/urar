# Design decisions

The rules URAR follows and why. For how game details are chosen, see [metadata-hierarchy.md](metadata-hierarchy.md). What changed in each version is in [CHANGELOG.md](../CHANGELOG.md).

## Principles

- **Local first.** No accounts, no telemetry, no server. The library lives in `%LOCALAPPDATA%\UrarData`. A Steam sign-in is optional and off by default.
- **Free and open source** (GPL-3.0). No shared API key is shipped, because a key in an open-source app is public and its rate limit is shared. Sources that need a key (IGDB) use the user's own, added in Settings.
- **Never touch the user's games.** Scanning and removing only change URAR's own data. A missing drive marks games as missing and never deletes them.
- **Minimal and consistent.** One font (Inter), five text sizes, two weights, a 4 and 8 point spacing grid, one button style. Colour is muted and each colour means one kind of data. `TypeScaleTests` enforces the scale.
- **Left out on purpose:** portable mode, random-game picker, personal note and rating fields, update check. Discover was removed and may return later.

## Play time and status

- URAR measures play time itself and never imports it. A game counts as running while any program from its own folder runs, so launchers are covered.
- Every session is saved as it happened. Only sessions of at least a minute add play time, a launch and "last played", and appear in Statistics.
- When the last program closes the session is saved at once. If the game returns within 20 seconds, the same session is extended.
- Status comes only from play history. **Playing:** played in the last 30 days. **Abandoned:** untouched for over 90 days. **Backlog:** never launched. **Finished:** only when the user marks it.

## Statistics

- Built only from what URAR recorded. Nothing is fetched. Time played outside URAR is not counted, and the page says how many sessions it rests on.
- A range switch (7 days, 30 days, year, all time) drives the page. Headline numbers show change against the previous period.
- Genre hours are split evenly across a game's genres so shares add up to 100%. Clicking a genre or game opens those games in the Library.

## Game details

- Identify the game first, then fill each field from the best source for that field. Where a game was installed from never decides its source. The user's own edits always win.
- Without a key the order is Steam, then GOG. With an IGDB key it is IGDB, Steam, GOG. Sources can be switched on or off and merged field by field in Settings.
- Store imports (Steam, Epic, GOG) only read local launcher files and only find installed games. Epic makes no web calls.
- Genres go through a small URAR vocabulary. Steam user tags are not used.

## Library

- Grid and List views. Clicking a game opens a details panel. The grid and list are virtualised, and covers load as cards appear, with the 150 most recent kept in memory.
- Covers use one 2:3 frame and screenshots one 16:9 frame; pictures of a very different shape are shown whole rather than cropped.
- Removing a game is remembered, so a scan does not bring it back. "Restore removed games" in Settings undoes it.

## Data safety

- The database has a version number and upgrades in numbered steps, each in a transaction, after an automatic copy. A library from a newer URAR is refused. These are our own steps, not EF Core migrations; moving to EF migrations later is possible by baselining at the latest version.
- A backup is one `.urar` file (manifest, database, artwork) with a SHA-256 for every file. Restore checks every file, refuses damaged or newer backups, caps what it writes, and keeps a copy of the current library. Keys are never included.
- Key files are encrypted with Windows DPAPI for the signed-in user. Settings and key files are written to a temporary file and then moved, so a crash cannot leave half a file.
- Start-up runs an integrity check and refuses a damaged library without changing it. Only one URAR runs at a time.

## Reliability and security

- Logs are one file per day, the last 14 kept, with keys and tokens hidden before anything is written. Nothing is sent anywhere.
- An unexpected error opens a plain error window with the log folder and a copy button, instead of closing silently.
- All web requests go through one client with a User-Agent, timeouts and no query strings in logs.
- GitHub Actions builds and tests every change on Windows with warnings as errors. CodeQL scans weekly, and Dependabot proposes updates.

## Not done yet

- Code signing and an installer.
- A `dotnet format` check in CI.
- Real EF Core migrations.
- Automated UI tests.
