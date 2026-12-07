using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class FilterChipViewModel : ObservableObject
{
    public FilterChipViewModel(string label, LibraryFilter filter, Action<FilterChipViewModel> onSelect)
    {
        Label = label;
        Filter = filter;
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public string Label { get; }
    public LibraryFilter Filter { get; }
    public IRelayCommand SelectCommand { get; }

    [ObservableProperty]
    private bool _isSelected;
}

public sealed record SortOption(string Label, LibrarySort Sort);
