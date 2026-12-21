using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Controls.Primitives;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();

        // The arrow keys need to know how many cards fit in a row (a card plus its gap).
        GamesScroll.SizeChanged += (_, e) =>
        {
            if (DataContext is LibraryViewModel vm)
            {
                vm.SetAvailableWidth(e.NewSize.Width);
            }
        };
        GamesScroll.AddHandler(PointerWheelChangedEvent, OnGamesWheel, RoutingStrategies.Tunnel);

        // The width of the details panel is the user's to set, and is remembered.
        if (UiStateStore.Load().DetailsWidth is { } saved && saved >= 360)
        {
            SplitGrid.ColumnDefinitions[2].Width = new GridLength(saved);
        }

        DetailsSplitter.DragCompleted += (_, _) =>
        {
            var width = SplitGrid.ColumnDefinitions[2].ActualWidth;
            UiStateStore.Update(s => s.DetailsWidth = width);
        };
    }

    /// <summary>Ctrl and the mouse wheel change how big the games are. Without Ctrl the wheel scrolls as usual.</summary>
    private void OnGamesWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Control) != 0 && DataContext is LibraryViewModel { IsList: false } vm)
        {
            vm.ZoomCards(e.Delta.Y > 0 ? 12 : -12);
            e.Handled = true;
        }
    }

    private void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is Control source && source.DataContext is GameCardViewModel card && DataContext is LibraryViewModel vm)
        {
            e.Handled = true;
            GameMenu.Open(source, card.IsHidden, card.IsFinished, card.IsRemoved, action => vm.RunGameActionAsync(card.Id, action));
        }
    }

    private void OnViewerBackdropPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        // Clicks on the arrows and the close button are theirs; only the dark area and the picture itself close it.
        if ((e.Source == sender || e.Source is Image) && DataContext is LibraryViewModel vm)
        {
            vm.Viewer.CloseCommand.Execute(null);
        }
    }
}
