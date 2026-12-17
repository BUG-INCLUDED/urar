# Contributing

Thanks for helping. URAR is small on purpose, so please open an issue before starting anything big.

## Set up

1. Install Windows and the .NET 10 SDK.
2. `dotnet build` then `dotnet test`. Both must pass; warnings are treated as errors.
3. `dotnet run --project src/Urar.Desktop` to try it.

## Ground rules

- **Keep it minimal.** The app is monochrome with muted accents, one font (Inter) and a fixed type and spacing scale. `TypeScaleTests` enforces the scale.
- **Local first.** No telemetry, no accounts. Network calls go through `Network.CreateClient`.
- **Never log or store secrets in the clear.** API keys live in encrypted local files only.
- **Add a test** for rules and data code. See `docs/decisions.md` for why things are the way they are.
- **Small pull requests,** one change each, with a one-line title that says what changed.

## Reporting bugs

Use the bug report form. Attach the newest log from Settings, Maintenance, Open log folder. Logs hide keys, but look through them before posting.
