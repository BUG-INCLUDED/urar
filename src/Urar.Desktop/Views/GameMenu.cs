using Avalonia.Controls;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop.Views;

/// <summary>The ••• menu and the right-click menu share one definition.</summary>
public static class GameMenu
{
    public static void Open(Control target, bool isHidden, Func<GameAction, Task> run)
    {
        var status = new MenuItem { Header = "Set status" };
        status.Items.Add(Item("Playing", GameAction.StatusPlaying, run));
        status.Items.Add(Item("Completed", GameAction.StatusCompleted, run));
        status.Items.Add(Item("Backlog", GameAction.StatusBacklog, run));
        status.Items.Add(Item("No status", GameAction.StatusNone, run));

        var menu = new ContextMenu();
        menu.Items.Add(Item("Edit metadata", GameAction.Edit, run));
        menu.Items.Add(Item("Fetch information", GameAction.FetchInfo, run));
        menu.Items.Add(Item("Match game…", GameAction.MatchGame, run));
        menu.Items.Add(Item("Information sources…", GameAction.ShowInformation, run));
        menu.Items.Add(status);
        menu.Items.Add(Item("Choose executable…", GameAction.ChooseExecutable, run));
        menu.Items.Add(Item("Open install folder", GameAction.OpenFolder, run));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(isHidden ? "Restore to library" : "Hide", GameAction.ToggleHidden, run));
        menu.Items.Add(Item("Remove from library…", GameAction.Remove, run));
        menu.Open(target);
    }

    private static MenuItem Item(string header, GameAction action, Func<GameAction, Task> run)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) => await run(action);
        return item;
    }
}
