# URAR (ⵓⵔⴰⵔ)

A minimalist, monochrome Windows game library, discovery and metadata app. Free and open source (GPL-3.0). Early alpha.

## Build and run

Requires the .NET 10 SDK.

```
dotnet build
dotnet run --project src/Urar.Desktop
```

## Layout

- `src/Urar.Domain`: entities and rules, no dependencies
- `src/Urar.Application`: use cases and interfaces
- `src/Urar.Desktop`: Avalonia UI
- `docs/`: decisions
