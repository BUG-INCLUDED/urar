namespace Urar.Desktop.ViewModels;

/// <summary>Everything the user can do to one game from a button, the ••• menu or a right-click.</summary>
public enum GameAction
{
    Play,
    Edit,
    FetchInfo,
    MatchGame,
    ShowInformation,
    ToggleFavorite,
    StatusPlaying,
    StatusCompleted,
    StatusBacklog,
    StatusNone,
    ChooseExecutable,
    OpenFolder,
    ToggleHidden,
    Remove,
}
