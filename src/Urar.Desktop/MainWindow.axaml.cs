using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        var remembered = UiStateStore.Load();
        if (remembered.WindowWidth is { } width && remembered.WindowHeight is { } height)
        {
            Width = Math.Max(MinWidth, width);
            Height = Math.Max(MinHeight, height);
        }

        if (remembered.Maximized)
        {
            WindowState = WindowState.Maximized;
        }

        Closing += (_, _) => UiStateStore.Update(state =>
        {
            state.Maximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal)
            {
                state.WindowWidth = ClientSize.Width;
                state.WindowHeight = ClientSize.Height;
            }
        });

        // Tunnelling lets the shortcuts see keys before a focused button swallows them.
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
    }

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var library = vm.Library;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);

        if (library.Viewer.IsOpen)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    library.Viewer.CloseCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Left:
                    library.Viewer.PreviousCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.Right:
                    library.Viewer.NextCommand.Execute(null);
                    e.Handled = true;
                    break;
            }

            return;
        }

        if (ctrl && e.Key == Key.F)
        {
            vm.ShowLibraryCommand.Execute(null);
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.N)
        {
            vm.ShowLibraryCommand.Execute(null);
            library.AddGameCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (ctrl && e.Key == Key.OemComma)
        {
            vm.ShowSettingsCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F5)
        {
            vm.Settings.ScanNowCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (vm.IsDiscover && vm.Discover.IsDetailsOpen)
            {
                vm.Discover.CloseDetailsCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Source is not TextBox && library.HasSelection && vm.IsLibrary)
            {
                library.CloseDetails();
                e.Handled = true;
            }
            else if (e.Source is TextBox && library.HasSearchText)
            {
                library.ClearSearchCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        // Everything below acts on the selected game, so stay out of the way while typing or in other pages.
        var typing = e.Source is TextBox or ComboBox;
        var onOtherButton = e.Source is Button b && !b.Classes.Contains("card");
        if (!vm.IsLibrary || library.IsEditing || typing || onOtherButton)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                library.RunOnSelected(GameAction.Play);
                break;
            case Key.F2:
                library.RunOnSelected(GameAction.Edit);
                break;
            case Key.Delete:
                library.RunOnSelected(GameAction.Remove);
                break;
            case Key.Left:
                library.MoveSelection(-1);
                break;
            case Key.Right:
                library.MoveSelection(1);
                break;
            case Key.Up:
                library.MoveSelection(-library.RowStep);
                break;
            case Key.Down:
                library.MoveSelection(library.RowStep);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
