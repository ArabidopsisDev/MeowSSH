using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Abstractions;

namespace MeowSSH.App.Views;

public partial class KnownHostManagerWindow : Window
{
    public KnownHostManagerWindow()
    {
        InitializeComponent();
    }

    public static async Task ShowAsync(
        Window owner,
        IKnownHostStore knownHostStore,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(knownHostStore);

        var viewModel = new KnownHostManagerViewModel(knownHostStore);
        await viewModel.LoadAsync(cancellationToken);
        var window = new KnownHostManagerWindow
        {
            DataContext = viewModel,
        };
        await window.ShowDialog<object?>(owner);
    }

    private KnownHostManagerViewModel? ViewModel => DataContext as KnownHostManagerViewModel;

    private async void CopyFingerprint_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: KnownHostListItemViewModel item })
        {
            return;
        }

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            ViewModel?.ReportClipboardUnavailable();
            return;
        }

        await clipboard.SetTextAsync(item.FingerprintSha256);
        await clipboard.FlushAsync();
        ViewModel?.ReportFingerprintCopied(item);
    }

    private async void DeleteKnownHost_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: KnownHostListItemViewModel item }
            || ViewModel is not { } viewModel)
        {
            return;
        }

        var confirmed = await ConfirmationWindow.ShowAsync(
            this,
            "删除已知主机",
            $"不再信任 {item.Endpoint}？",
            $"算法：{item.KeyAlgorithm}\n指纹：{item.FingerprintSha256}",
            "删除记录",
            isDestructive: true);
        if (confirmed)
        {
            await viewModel.DeleteAsync(item);
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close(null);
}
