using System.Collections.ObjectModel;

namespace MeowSSH.App.ViewModels;

public sealed class CommandPaletteViewModel : ViewModelBase
{
    private readonly IReadOnlyList<CommandPaletteItem> _items;
    private string _query = string.Empty;
    private CommandPaletteItem? _selectedItem;

    public CommandPaletteViewModel(IEnumerable<CommandPaletteItem> items)
    {
        _items = items.ToArray();
        Refresh();
    }

    public ObservableCollection<CommandPaletteItem> Results { get; } = new();

    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value ?? string.Empty))
            {
                Refresh();
            }
        }
    }

    public CommandPaletteItem? SelectedItem
    {
        get => _selectedItem;
        set => SetProperty(ref _selectedItem, value);
    }

    public string ResultSummary => Results.Count == 0
        ? "没有匹配的命令"
        : $"{Results.Count} 个可用结果";

    private void Refresh()
    {
        var previous = SelectedItem;
        Results.Clear();
        foreach (var item in CommandPaletteMatcher.Filter(_items, Query))
        {
            Results.Add(item);
        }

        SelectedItem = previous is not null && Results.Contains(previous)
            ? previous
            : Results.FirstOrDefault();
        OnPropertyChanged(nameof(ResultSummary));
    }
}
