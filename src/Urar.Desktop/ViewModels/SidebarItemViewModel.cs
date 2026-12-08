using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Games;

namespace Urar.Desktop.ViewModels;

/// <summary>A collection (All games, Favorites...) or a tag in the sidebar.</summary>
public sealed partial class SidebarItemViewModel : ObservableObject
{
    public SidebarItemViewModel(string label, LibraryFilter filter, string? tag, Action<SidebarItemViewModel> onSelect)
    {
        Label = label;
        Filter = filter;
        Tag = tag;
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public string Label { get; }
    public LibraryFilter Filter { get; }
    public string? Tag { get; }
    public IRelayCommand SelectCommand { get; }

    [ObservableProperty]
    private int _count;

    [ObservableProperty]
    private bool _isSelected;
}
