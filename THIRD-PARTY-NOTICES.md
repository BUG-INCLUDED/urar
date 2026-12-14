# Third-party notices

URAR is released under the GNU General Public License v3.0 (see `LICENSE`). It is built on the open-source components below. Each keeps its own licence; the licences listed are the ones the authors publish, and every one of them can be used inside a GPL-3.0 program.

## Libraries that ship with URAR

| Component | Licence |
| --- | --- |
| Avalonia (Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent) | MIT |
| SkiaSharp and HarfBuzzSharp (brought in by Avalonia) | MIT |
| CommunityToolkit.Mvvm | MIT |
| Microsoft.Extensions.DependencyInjection | MIT |
| Microsoft.EntityFrameworkCore.Sqlite and Microsoft.Data.Sqlite | MIT |
| SQLitePCLRaw (including the bundled SQLite library) | Apache-2.0; SQLite itself is in the public domain |
| System.Security.Cryptography.ProtectedData | MIT |
| Serilog and Serilog.Sinks.File | Apache-2.0 |

## Fonts that ship with URAR

| Font | Licence | Licence text |
| --- | --- | --- |
| Inter | SIL Open Font License 1.1 | `src/Urar.Desktop/Assets/Fonts/Inter-LICENSE.txt` |
| JetBrains Mono | SIL Open Font License 1.1 | `src/Urar.Desktop/Assets/Fonts/JetBrainsMono-LICENSE.txt` |

## Used only to build and test

xUnit (Apache-2.0), Microsoft.NET.Test.Sdk (MIT) and the .NET SDK (MIT).

## Online services

Game information and pictures come from the public pages and APIs of Steam, GOG and, if you add your own key, IGDB (a Twitch service). URAR asks for them only when you use those features. Names, logos and artwork belong to their owners.
