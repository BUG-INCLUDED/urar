<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/logo/urar-lockup-white.svg">
    <img src="assets/logo/urar-lockup-black.svg" alt="URAR" width="360">
  </picture>
</p>

# URAR (ⵓⵔⴰⵔ)

[![CI](https://github.com/BUG-INCLUDED/urar/actions/workflows/ci.yml/badge.svg)](https://github.com/BUG-INCLUDED/urar/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/BUG-INCLUDED/urar?include_prereleases&label=release)](https://github.com/BUG-INCLUDED/urar/releases)

A minimalist, monochrome game library for Windows. It finds the games you already have, times how you play them, and shows it back as plain statistics. Free and open source (GPL-3.0).

> **Status: early alpha.** It works, but expect rough edges and changes. Back up your library from Settings before updating.

**[Download URAR 0.1.0-alpha.3 for Windows](https://github.com/BUG-INCLUDED/urar/releases/download/v0.1.0-alpha.3/URAR-Setup-0.1.0-alpha.3.exe)** (installer, Windows 10 or 11, 64-bit) · [Other downloads and release notes](https://github.com/BUG-INCLUDED/urar/releases/tag/v0.1.0-alpha.3)

<p align="center">
  <img src="docs/images/themes.png" alt="URAR in its four themes: Carbon, Pitch OLED, Graphite and Light" width="900">
</p>

## What it does

- **Library:** finds games from Steam, Epic Games, GOG and folders you choose. Grid and list views, search, filters and sorting. Your game files are never changed.
- **Play time:** start a game from URAR and every session is timed exactly, even when a launcher opens first. Only sessions of a minute or more are shown and counted.
- **Statistics:** hours by week, month or year, a genre breakdown, a comparison with the previous period, and click-through to the games behind each bar.
- **Game details:** covers, genres, developers and dates from Steam and GOG, and from IGDB if you add your own free key.
- **Backup:** one `.urar` file holds your library and artwork, with a checksum for every file.
- **Local first:** no account and no tracking. Everything lives in `%LOCALAPPDATA%\UrarData`. Keys you add are stored encrypted for your Windows user.

## Screenshots

**Grid view**

![The library as a grid of covers](docs/images/library-grid.png)

**List view**

![The library as a list](docs/images/library-list.png)

**Statistics**

![Statistics for the last 7 days](docs/images/statistics.png)

## Install

Download `URAR-Setup-<version>.exe` from [Releases](https://github.com/BUG-INCLUDED/urar/releases) and run it. No admin rights are needed. A plain zip is there too, and [Getting started](docs/getting-started.md) has the details, including the one-time Windows SmartScreen prompt.

## Build and run

Requires Windows and the .NET 10 SDK.

```
dotnet build
dotnet test
dotnet run --project src/Urar.Desktop
```

## Project layout

| Folder | Purpose |
| --- | --- |
| `src/Urar.Domain` | Entities and rules, no dependencies |
| `src/Urar.Application` | Use cases and interfaces |
| `src/Urar.Data` | SQLite storage, scanning, metadata sources, backup |
| `src/Urar.Desktop` | The Avalonia user interface |
| `tests/Urar.Tests` | Automated tests |
| `docs/` | Getting started, design decisions and how game details are chosen |

## Contributing and security

See [CONTRIBUTING.md](.github/CONTRIBUTING.md). To report a security problem privately, read [SECURITY.md](.github/SECURITY.md).

## Licence

GPL-3.0, see [LICENSE](LICENSE). Third-party components and fonts are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
