using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using MeowSSH.App.ViewModels;

namespace MeowSSH.App.Views;

public partial class CommandPaletteWindow : Window
{
    public CommandPaletteWindow()
        : this(Array.Empty<CommandPaletteItem>())
    {
    }

    private CommandPaletteWindow(IEnumerable<CommandPaletteItem> items)
    {
        InitializeComponent();
        DataContext = new CommandPaletteViewModel(items);
        Opened += (_, _) =>
        {
            PaletteSearchBox.Focus();
            PaletteSearchBox.SelectAll();
        };
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    public static Task<CommandPaletteItem?> ShowAsync(
        Window owner,
        IEnumerable<CommandPaletteItem> items) =>
        new CommandPaletteWindow(items).ShowDialog<CommandPaletteItem?>(owner);

    private CommandPaletteViewModel? ViewModel => DataContext as CommandPaletteViewModel;

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close(null);
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Down or Key.Up && ViewModel is { Results.Count: > 0 } viewModel)
        {
            var currentIndex = Math.Max(0, viewModel.Results.IndexOf(viewModel.SelectedItem!));
            var delta = e.Key == Key.Down ? 1 : -1;
            var nextIndex = (currentIndex + delta + viewModel.Results.Count) % viewModel.Results.Count;
            viewModel.SelectedItem = viewModel.Results[nextIndex];
            PaletteResultsBox.ScrollIntoView(viewModel.SelectedItem);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            Complete();
            e.Handled = true;
        }
    }

    private void Results_DoubleTapped(object? sender, TappedEventArgs e) => Complete();

    private void Complete()
    {
        if (ViewModel?.SelectedItem is { } item)
        {
            Close(item);
        }
    }
}
