namespace Urar.Desktop.ViewModels;

/// <summary>One row of the grid. The grid is a list of rows so only the rows on screen are drawn.</summary>
public sealed class GameRowViewModel(IReadOnlyList<GameCardViewModel> cards)
{
    public IReadOnlyList<GameCardViewModel> Cards { get; } = cards;
}
