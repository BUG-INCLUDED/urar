# Getting started

## Install

1. Download `URAR-Setup-<version>.exe` from the [Releases page](https://github.com/BUG-INCLUDED/urar/releases) and run it. It installs for your Windows user only, so it needs no admin rights.
2. URAR is not code-signed yet, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**.
3. At the end, leave **Start URAR** ticked.

Prefer no installer? Download the zip instead, unzip it anywhere and run `Urar.Desktop.exe`.

To remove URAR, use **Settings, Apps** in Windows (or delete the folder if you used the zip). Your library stays in `%LOCALAPPDATA%\UrarData` until you delete that too.

To check a download, compare its SHA-256 hash with `SHA256SUMS.txt` on the release page. In PowerShell: `Get-FileHash <file>`.

## First run

1. Choose **Find my games**. URAR reads Steam, Epic Games and GOG from the files they leave on your PC, and you can add any other folder.
2. Open **Settings, Game information** and choose **Fetch information** to add covers and details. This works without a key, using Steam and GOG.
3. Start games from URAR. Each session is timed, and **Statistics** fills in as you play. Sessions shorter than a minute are not counted.

## Optional: an IGDB key

IGDB gives richer details but needs your own free key.

1. Create a free application at the Twitch developer console and copy its Client ID and Client Secret.
2. Paste them into **Settings, Game information**. They are stored encrypted for your Windows user and are sent only to Twitch and IGDB, to sign in and to ask for game details. Without a key, URAR asks Steam Store and GOG for game details instead, and sends them the game's name.

Never post these in an issue or share a screenshot that shows them.

## Back up your library

**Settings, Maintenance, Back up** saves one `.urar` file with your library and artwork. Do this before updating while URAR is in alpha. **Restore** reads that file back and keeps a copy of what it replaces.

## When something goes wrong

**Settings, Maintenance, Open log folder** holds one log file per day, with keys hidden. Attach the newest one to a [bug report](https://github.com/BUG-INCLUDED/urar/issues/new/choose) after looking through it.
