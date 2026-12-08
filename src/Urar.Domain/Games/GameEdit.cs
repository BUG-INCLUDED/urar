namespace Urar.Domain.Games;

/// <summary>The fields a user can change by hand in the metadata editor.</summary>
public sealed record GameEdit(
    string Name,
    string? Developer,
    string? Publisher,
    string? Description,
    DateOnly? ReleaseDate,
    IReadOnlyList<string> Genres,
    IReadOnlyList<string> Tags,
    string? Series,
    string? Franchise);
