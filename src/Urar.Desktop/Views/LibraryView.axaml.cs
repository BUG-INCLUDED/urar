using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();

        // The arrow keys need to know how many cards fit in a row (a card plus its gap is 146 wide).
        GamesScroll.SizeChanged += (_, e) =>
        {
            if (DataContext is LibraryViewModel vm)
            {
                vm.GridColumns = Math.Max(1, (int)(e.NewSize.Width / 146));
            }
        };
    }

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e) => CloseQuickView();

    private void OnCloseQuickViewClick(object? sender, RoutedEventArgs e) => CloseQuickView();

    private void OnQuickMoreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control button && DataContext is LibraryViewModel { SelectedDetails: { } details })
        {
            GameMenu.Open(button, details.IsHidden, details.RunAsync);
        }
    }

    private void OnCardContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is Control source && source.DataContext is GameCardViewModel card && DataContext is LibraryViewModel vm)
        {
            e.Handled = true;
            GameMenu.Open(source, card.IsHidden, action => vm.RunGameActionAsync(card.Id, action));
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

    private void CloseQuickView()
    {
        if (DataContext is LibraryViewModel vm)
        {
            vm.CloseQuickViewCommand.Execute(null);
        }
    }
}
