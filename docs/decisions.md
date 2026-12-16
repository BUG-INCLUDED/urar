# Decisions

A running record of what was decided and why. Newer decisions replace older ones where they conflict; the replaced line says so.

## Project

- Open source (GPL-3.0), free of charge. Local-only in version 1: no accounts.
- .NET 10 LTS, Avalonia 12, Clean Architecture, MVVM. SQLite with EF Core. SkiaSharp, not ImageSharp.
- Native window chrome for v1. Placeholder logo, no watermark.
- Achievements are deferred until after the core features work.
- Library size is not a concern when designing.
- Left out on purpose: portable mode, random-game picker, personal note and rating fields, update check.

## Library views

- Three views, switched from the header: Details (list on the left, selected game on the right), Grid (full-width cards), List (compact rows). The choice is remembered.
- Long game names must never push icons, badges or stars out of place in any view: names are capped to a few lines or one line and cut with "…", and the full name shows on hover.
- Clicking a game selects it. In Grid view a short popup shows the essentials and a Play button. Double-click launches.
- Clear library lives in Settings, never in the library header. Edit metadata, status, choose executable, open folder, hide and remove live in the ••• menu and the right-click menu. "Restore" appears there only for hidden games.
- Removing a game never touches its files. Scanned games that are removed are remembered so a scan does not bring them back; "Restore removed games" in Settings undoes it.

## Scanning

- Name hierarchy and launch-program rules are in `metadata-hierarchy.md`.
- The launch program is asked about only when the scan is unsure, but "Choose executable" is always in the menu.
- A missing drive never deletes games; they are marked missing.

## Testing

- Nothing is tested until the user says "test time", and only once the code is working. Then there is one consolidated checklist, which includes getting the IGDB key.

## Metadata: the engine

- **Identify first, then merge per field.** Where a game was installed from never decides where its details come from. Store imports (Steam, Epic, GOG) only discover that a game exists and supply a name and ID as a hint.
- Once identified, each field comes from the best source for that field, whichever store the game came from. A GOG game that is also on Steam can use Steam's description and artwork. Details in `metadata-hierarchy.md`.
- **No key needed for the default experience.** Requiring every user to get a developer key is not acceptable. The default sources are keyless: Steam Store and GOG catalog data, with Wikidata for cross-links and specific genres.
- IGDB stays as an optional source for users who add their own free Twitch key. A shared key inside an open-source app is not an option (it would be public, could be revoked, and the rate limit is shared). A small hosted proxy for IGDB is a "decide later" item, because it needs infrastructure and sends game names to a server.
- SteamGridDB (artwork, the only realistic source of logos) is optional for the same reason: it needs a key.
- RAWG is a possible extra keyed source. Its terms need reading first.
- Steam user-generated tags are not used. They are mostly noise. Genres go through a small URAR vocabulary (roughly 40 to 60 specific terms, shipped as an editable file); anything unmapped is dropped, and a genre from a lower-trust source only counts when another source agrees.
- Every field remembers which source it came from, and each source's raw answer is cached per game, so changing the priority order re-merges without new searching.
- The user's own edits always win over every source.
- Sources not to use: MobyGames (paid), and scraping sites with no API (GameFAQs, Metacritic, HowLongToBeat).

## Roadmap

1. Chunk 4 (done, untested): IGDB provider, fetching, Match dialog.
2. Store import (Steam, Epic, GOG) from local files, as discovery only, with duplicate merging. Done, untested.
3. Keyless catalog sources with name matching. Steam Store and GOG are done (untested).
4. Wikidata for cross-links and specific genres.
5. The merge engine: per-field priority, genre vocabulary, provenance, cache. Likely alongside real EF migrations.
6. Grid density slider and a virtualised grid and list.
7. Backup and restore (`.urar`), then statistics.

## Store import (done, untested)

- Reads only local launcher files: Steam `libraryfolders.vdf` and `appmanifest_*.acf`, Epic `.item` files in ProgramData, GOG registry entries (and `goggame-*.info` for the play task). No logins, no network.
- Installed games only. Owned-but-uninstalled games would need a store account or key, which the local-only rule excludes.
- A store game found in a folder the scan already knows is linked to the existing entry (same install folder), so it is never listed twice. The same holds the other way round: the folder scan skips any folder a game already owns.
- Steam tools and runtimes (Proton, Steamworks redistributables, Linux runtimes) and Epic engines or unfinished installs are skipped. GOG add-ons are skipped.
- The store name replaces a folder name, but never a name you edited and never an online match.
- A removed game stays removed; a game the store no longer lists is marked missing by the folder check, never deleted.
- Launching keeps using the game's program. A Steam game with no program found is handed to Steam (`steam://rungameid/...`); playtime is not tracked for those.
- Settings: "Also find games installed through Steam, Epic Games and GOG" (on by default). Scan now and the startup scan run the store import first, then the folder scan. The welcome screen's "Find my games" does the same.

## Metadata sources (done, untested)

- Sources are interchangeable behind one interface. Settings has a "Default source": Automatic, Steam Store, or IGDB.
- Automatic means IGDB when its key is set up (it is richer), otherwise a source that needs no key. A new user with no key therefore gets Steam Store with nothing to set up. An explicit choice always wins.
- Steam Store (keyless) gives description, developer, publisher, release date, official genres, cover, hero, logo and up to five screenshots. Its genres are coarse; specific genres come later from Wikidata and the genre vocabulary.
- Only one source is used per lookup for now. Filling gaps from several sources and per-field priority belong to the merge engine.
- Games not recognised after "Fetch for games without information" open a review popup with one page per game (search, pick a match, or skip). It can also be opened any time from Settings → Review unrecognised games.

## Sources considered for "keyless and reliable"

- Steam Store and GOG qualify: no key, no account, real artwork and text. GOG has no official public API, so its reader accepts several spellings of each field and leaves missing ones empty; the first run on a real machine is the real test.
- Wikidata and Wikipedia are keyless and dependable but give facts and a summary, not artwork or screenshots. They belong inside the merge engine as extra facts (specific genres, cross-catalog IDs), not as a default source.
- Epic and the Microsoft Store have no official public API, itch.io and RAWG need a key, and IGDB needs a key: none of these are default candidates.

## Pictures

- Covers are shown in one 2:3 frame and screenshots in one 16:9 frame everywhere. A picture close to the frame's shape fills it; a picture of a very different shape (a wide Steam header used as a cover) is shown whole instead of being cut up.
- Screenshots in the details panel are thumbnails; a click opens a full-window viewer with arrows, Left and Right keys, Esc or a click to close.


## Multiple sources and per-field choice

- Sources are switched on or off in Settings → Sources and priorities. One source on means only that source is asked. Several on means each game is asked at all of them and the answers are merged field by field. Nothing chosen yet means only the default source, as before.
- Identify first, merge after. Each source identifies the game itself (a saved id, the Steam or GOG install id, or a name search with the usual safe matching). Where the game was installed from does not decide where its information comes from.
- Every source's answer is saved per game (table MetadataSnapshots), so changing a preference or picking a source for one detail needs no network, except for new pictures.
- Presets: Best quality (default), Prefer Steam, Prefer IGDB, Custom per field. Best quality takes covers, banners, logos and screenshots from Steam first, descriptions, dates and genres from IGDB first, developers and publishers from Steam first.
- Per game: ••• → Information sources… shows each source's answer side by side. A pick pins that field to that source and replaces a hand edit. Reset to automatic drops the pin and the lock. Fields show where they came from.
- Genres go through a small URAR vocabulary (GenreVocabulary, about 50 terms). Names not on the list are dropped.
- One source failing (blocked, offline) does not stop the others when several are on. With one source on, its error is shown.
- Database: until real EF migrations exist, UrarDatabase.UpgradeSchemaAsync adds the new columns and table. Real migrations are generated on the Windows machine (`dotnet ef migrations add`), because the sandbox has no .NET SDK.
- Not yet: preview before applying a bulk fetch, undo last bulk fetch, background fetch with progress and Cancel, a second source's agreement for low-trust genres, automatic fallback to the next source.

## Automatic order and fallback

- With no sources chosen by hand (Automatic), URAR asks one source first and moves to the next only when the first does not know the game or cannot be reached. The order is: a source with a saved key (IGDB) first, then Steam, then GOG. A default picked in Settings goes first instead.
- A new install therefore starts on Steam, with GOG as the fallback, and nothing to set up.
- Choosing sources by hand in Sources and priorities turns the fallback off: the sources switched on are all asked and merged, and no others. "Use automatic" in that window goes back.

## Status and banner frames

- Status shows only what play history says: Playing (played in the last 30 days) or Abandoned (played, then nothing for over 90 days). A game never started shows nothing.
- Finished is set only by the user, from the ••• menu ("Mark as finished" / "Remove finished mark"). "Finished (estimated)" is deferred until time-to-beat data exists.
- The old stored Playing and Backlog values are ignored; no migration needed.
- The hero banner frame follows the source it came from: Steam 1920x620, GOG 1600x670, IGDB 16:9 (height capped). Unknown sources use Steam's shape.

## Statistics

- Built only from what URAR recorded: the library and its play sessions. Nothing is fetched, no account needed. Time played outside URAR is not counted.
- Headline numbers (total, last 7 and 30 days, games played, launches), most played games, genres and studios by hours, library by genre and by status.
- Sidebar no longer lists Installed and Missing.

## Steam account (optional)

- Off by default. Sign in with Steam's own OpenID page in the browser (a temporary loopback address receives the reply, URAR asks Steam to confirm it); the password never reaches URAR. No server.
- Reading data uses the user's own free Steam Web API key, saved only in `steam-account.json` in the data folder. Never in the repo, never in chat. The Steam profile's game details must be public.
- "Bring in Steam playtime" updates only games already in the library: Steam's lifetime playtime counts when larger than URAR's (no double counting), and its last-played date counts when newer. It adds no games.
- The sidebar has a "Not installed" collection (not installed, or install folder gone).
- Not built yet: showing achievements, manual ticking for games Steam does not track, GOG sign-in. Epic is skipped (no public API).

## Steam achievements

- Shown in a game's details for games with a Steam id, when the Steam account is connected: unlocked count, each achievement with description, unlock date and the share of players who have it. Unlocked first (newest on top), then the commonest locked. The first 40 are listed.
- Read on demand from the Steam Web API with the user's own key and remembered for the run; "Bring in Steam playtime" and disconnecting clear it. Nothing is stored in the database.
- Needs the Steam profile's game details to be public. Games with no achievements show no section.
- Not built: icons, a hidden-achievement reveal, manual ticking for games Steam does not track, GOG.

## Discover

- Recommends games the user does not have. No account, no key. Runs in the background when the page is opened and the last run is over a week old (or none), and is remembered in the data folder (`discover`). Refresh runs it again.
- Sources: Wikidata's public query service (series, developer, publisher, genre, how well known, Steam and GOG ids) and Steam's public store pages (description, picture, price for the top 40). With the Steam account connected, Steam also gives what you own (left out of the results) and your playtime (taste).
- Ranking: genre first (your genres weighted by hours played, on the 34-genre list; labels outside it are ignored), then bonuses for sharing a series (3), developer (2) or publisher (1) with a game you play, then how well known the game is. Each recommendation says why.
- Games already in the library or owned on Steam are dropped by Steam id and by name. Installed or not does not matter. "Not interested" hides a game for good.
- Links: Steam by id; GOG by its store name when Wikidata knows it, otherwise a GOG search; Epic always a search (Epic has no public lookup).
- Known limits: games with no Wikidata entry are never found; library games with no Steam id seed by exact name only; the GOG link depends on Wikidata having the GOG id; no "people who own this also own" suggestions (needs a server).

## Statistics, second round

- A range switch (7 days, 30 days, year, all time) drives the whole page. Shorter ranges count recorded sessions only; all time uses each game's total, which includes playtime brought in from Steam (Steam's hours have no dates).
- Headline numbers (played, games played, launches) show the change against the period just before, except all time.
- Hours-over-time chart: a column per day (week, month) or per month (year, all time, at most 24), stacked by the four biggest genres plus Other, in six muted colours (Other stays grey).
- Genre hours are split evenly across a game's genres, so shares add up to 100%. Games with no genre count as "No genre".
- Not built: a habits grid (weekday and time of day), click-through from a bar to its games.

## Time stays local; Steam is for achievements

- Playtime, launches and last played are always measured by URAR, never imported from Steam. The "Bring in Steam playtime" import was removed.
- Steam is used for achievements, and its owned-games list only to keep games you own out of Discover. Discover's taste profile comes from local playtime (or the library itself for a new user).
- A game counts as running while any program from its own folder runs, so launcher stubs and games started through Steam are timed too. A game started through Steam that never shows up leaves no session. Each finished session is now saved, which is what Statistics counts for the shorter ranges (history from before this change has none).

## Discover, second round

- Store links exist only when the store has the game: Steam by id or an exact-name lookup, GOG by its own catalog (Wikidata's "game/xyz" id is trimmed to the store name), Epic by its store-front search where it answers. No guessed search links.
- Names that differ only by an edition word at the end (Redux, Remastered, Complete, Definitive...) are the same game, for leaving out owned games, for finding store pages, and for listing a game once. A remake is a different game.
- Wikidata questions are small (series, developer and publisher asked separately), spaced out, retried when it answers 429 or 5xx, and one failing question no longer cancels the rest.
- Sort: best match, newest, oldest, price low or high, name; unknown dates and prices come last. The card shows price and full release date.
- Refreshes by itself a minute after URAR starts when the last run is over a week old, unless turned off in Settings.

## Library layout, themes and Settings (visual round)

- The Library has two views, **Grid** and **List**, switched by text buttons in the top bar. Clicking a game opens its details in a full-height panel on the right (✕ or Esc closes it). The details pop-up is gone from the Library.
- Cards and rows follow the reference: status badge over the cover (Playing, Abandoned, Finished, Backlog for never started), tabular Inter figures, bordered tiles.
- "Add game" left the toolbar. Adding one game by hand lives in Settings → Library, and URAR scans the saved folders on every start (the on/off switch was removed).
- Discover is a grid of tall covers with the release date as a badge. Clicking a card opens the pop-up (price, date, why, Steam/GOG/Epic only where the game exists). The page shows the saved run at once, pictures decode off the UI thread, and a refresh enriches six games at a time and shows the ranked list before pictures arrive.
- Four themes: Carbon (the original), Pitch OLED, Graphite, Light (warm paper white). Chosen in Settings → Appearance and applied at once. The small dialog windows (confirm, match, information sources) stay dark in every theme for now.
- Settings is split into pages on the left: Library, Appearance, Game information, Steam account, Maintenance.

## Store rules, shared Steam catalog and visual round two
- Playing and Abandoned need at least 5 minutes of play (`StatusRules.MinPlaytime`); a shorter launch shows "Started" and "< 1 min". "Reset play time…" in the ••• menu clears total, launches, last played and saved sessions.
- Details panel: genre, publisher and platform are chips under the title; screenshots keep a fixed 150x84 size and wrap; a Fetch information button sits under About. Library tiles have equal heights. Dialogs follow the theme. Discover pop-up is 560 wide with a small cover.
- `StoreRules` (Application, pure and tested) holds the rules as data: name keys, edition rank (Redux/Remastered/Definitive above Complete/GOTY/Deluxe above the plain game), remakes are different games, add-on words (Expansion, DLC, Season Pass, Soundtrack, Demo, Mod), owned-prefix rule, availability, and a one-third cap per first genre.
- DLC and expansions are marked (badge and "Expansion of X"), never removed; the switch "Hide DLC and expansions" in Discover is off by default.
- Store buttons show unless the page says the game is not for sale. When Steam could not be asked (unknown), the button still shows.
- `SteamCatalog` is the one shared copy of Steam data: the app list (weekly, indexed by name keys, store search as fallback if the list is unavailable) and each app's store page (14 days, per country, one rate gate for everyone). Metadata, Discover and prices read from it.
- Prices use the country of the linked Steam account (GetPlayerSummaries), else the Windows region, else US.
- Epic stays link-only. The lookup sends browser-like headers and Discover shows a note when Epic refuses.
- Settings, Game information shows which sources will answer.

## Discover removed (batch 1)
- Discover (page, engine, store links, shared Steam catalog, rules engine, Wikidata client) is removed from URAR for now. It loaded the system and depended on endpoints we do not control. It is a "to be added later" feature; the last commit that has it is tagged `discover-v1`.
- Epic is local-only: URAR reads installed Epic games and makes no web calls to Epic.
- Metadata fetches one Steam game directly again; no shared catalog or app list is downloaded.
- Parking lot after 1.0: Discover (from `discover-v1`), PCGamingWiki, IGDB external_games, IsThereAnyDeal.

## Data safety (batch 2)
- The database has a version number (SQLite `user_version`). A new library is created from the current model and stamped with the latest version. An existing one runs the numbered steps in `SchemaMigrations`, each in a transaction, after an automatic copy in `UrarData\backups` (newest five kept). A library from a newer URAR is refused, not touched.
- These are our own numbered steps, not EF Core migration files, because the EF tool needs a machine with the SDK. Adding a column means adding a step; `MigrationTests` fails if an upgraded old database differs from a new one. Moving to EF migrations later is possible by baselining at the latest version.
- Backup is a `.urar` zip: manifest (format, app version, database version, date, game count), the library database and the artwork. Keys and settings are not included. Restore checks the manifest and the database, refuses newer or damaged backups, keeps a copy of the current library, keeps the old artwork folder as `artwork.before-restore-*`, and closes URAR; the next start upgrades an older restored library.
- Backup and restore live in Settings, Maintenance.

## Reliability (batch 3)
- Log: one file per day in `UrarData\logs`, the last 14 kept (Serilog). Everything goes through `LogRedactor` first, so keys, secrets, client ids and tokens are written as `[hidden]`; `Network` also logs web addresses without their query string. Nothing is sent anywhere.
- Crash screen: an error in the interface or at start-up opens a plain "Something went wrong" window (open log folder, copy details, continue or close) instead of closing silently. Damaged, too-new or failed-upgrade libraries get their own message. The window is built in code so it works even when the rest of the interface could not start.
- One way to make web requests (`Network.CreateClient`): User-Agent `URAR/<version> (+repository)`, 15 second timeout (30 for artwork), 10 second connect timeout. Per-source on/off switches already exist in Settings, Game information.
- Play sessions under one minute are not recorded.
- The folder scan can be cancelled with a Cancel button; games found so far are kept and nothing is removed.
- Only one URAR runs at a time (a second start does nothing).
- Settings and key files are written to a temporary file and then moved over the real one, so a crash cannot leave half a file.
- SQLite opens with foreign keys on and a 10 second busy wait; an existing library gets a quick integrity check at start-up and a damaged file is refused and left untouched.

## Security and CI (batch 4)
- Key files (`igdb-key.json`, `steam-account.json`) are encrypted with Windows DPAPI for the signed-in user (`SecretFile`). An older plain file is read once and rewritten encrypted. A file that cannot be opened (another Windows user or computer, or damaged) counts as "no key". Backups never include keys.
- Backups carry a SHA-256 for every file (`checksums.json`); a restore checks each one and refuses a mismatch or a missing file. Older backups without checksums still restore. A restore stops if it would write more than 64 GiB.
- GitHub Actions: build and test on every push and pull request on Windows, with warnings as errors in CI only (local builds stay lenient). CodeQL scans C# on every push and weekly. Dependabot proposes NuGet and Actions updates weekly, Avalonia packages grouped.
- `THIRD-PARTY-NOTICES.md` lists every component and its licence; `CHANGELOG.md` follows Keep a Changelog; the version shows in Settings, Maintenance.
- Not done yet: `dotnet format` check in CI (the code has never been formatted by the tool), code signing, installer.

## Library and play sessions (batch 5)
- Every play session is saved as it happened, short or long. Only sessions of at least a minute (`PlaySession.MinimumShown`) add play time, a launch and "last played" to a game and appear in Statistics, so the limit can change later without losing anything.
- Statuses have no minimum play time: Playing = played in the last 30 days, Abandoned = last played more than 90 days ago, Finished only when marked, Backlog = never launched (a run under a minute leaves a game in Backlog).
- When the last program of a game closes, the session is saved at once and the Library refreshes. If the game comes back within 20 seconds (a restart or a launcher hand-over) the same session is extended, not duplicated.
- The Library is virtualised: the list uses an `ItemsRepeater`, and the grid is cut into rows (`GameRowViewModel`) that an `ItemsRepeater` draws only when visible. Covers load when a card is first drawn and only the most recent 150 stay in memory (`CoverCache`).

## Settings and type scale (batch 7)
- Type scale: five sizes (12 caption, 14 body, 16 subtitle, 20 title, 28 display) and two weights (Normal, Bold). The sizes are resources in `App.axaml` (`FontSizeCaption` and so on) and constants in `TypeScale` for windows built in code. Everything that was 11, 13, 15, 18, 22, 24 or 32 moved to the nearest size; SemiBold became Bold and Medium became Normal. Statistics figures are 20, page titles 28.
- Spacing sits on a 4 and 8 point grid (0, 4, 8, 12, 16, 20, 24, 32, 40, 48, 64). Odd values moved to the nearest step. The grid gap between Library cards is now 16 (view and view model agree).
- `TypeScaleTests` reads every `.axaml` file and fails when a size, weight or spacing value is off the scale, so it cannot drift back.
- Settings, Maintenance gained "Data and logs" (open the data or log folder) and an About row (version, licence, source code and licences links). Game information got a label above the bulk fetch buttons.
- Monospace is used only for figures (counts, times); nothing is set in capitals except the cover title of a game that has no cover.

## Backlog (open items)

- No automated UI tests for the new screens.

Earlier backlog: backup/restore (.urar), "Needs attention" collection, real EF migrations, Statistics habits grid and click-through, achievement icons, Inter font bundling, NU1903 SQLite warning, commit signing, virtualised list and grid, per-game preview before bulk metadata apply.
