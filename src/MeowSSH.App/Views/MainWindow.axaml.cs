using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;

namespace MeowSSH.App.Views;

public partial class MainWindow : Window
{
    private bool _updatingThemeSelection;
    private bool _applicationCloseApproved;
    private bool _applicationClosePromptOpen;

    public MainWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
        DataContextChanged += (_, _) => UpdateActualTheme();
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    private async void OnOpened(object? sender, EventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        viewModel.ShowProfileEditorAsync = (profile, quickConnect) =>
            ProfileEditorWindow.ShowAsync(this, profile, quickConnect);
        viewModel.ShowCredentialPromptAsync = profile =>
            CredentialPromptWindow.ShowAsync(this, profile);
        viewModel.ShowHostKeyPromptAsync = context =>
            HostKeyPromptWindow.ShowAsync(this, context);
        viewModel.ConfirmDeleteProfileAsync = profile =>
            ConfirmationWindow.ShowAsync(
                this,
                "删除会话",
                $"删除“{profile.Name}”？",
                $"{profile.Username}@{profile.Host}:{profile.Port} 的连接参数将从本机移除。",
                "删除",
                true);
        viewModel.ConfirmCloseTabAsync = tab =>
            ConfirmationWindow.ShowAsync(
                this,
                "关闭 SSH 会话",
                $"关闭“{tab.Title}”？",
                "当前 SSH 连接将立即断开。",
                "关闭会话",
                false);
        viewModel.ThemeChangedAsync = ApplyThemeAsync;

        await viewModel.InitializeAsync();
        UpdateActualTheme();
    }

    private Task ApplyThemeAsync(ThemePreference preference)
    {
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = preference switch
            {
                ThemePreference.Light => ThemeVariant.Light,
                ThemePreference.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }

        _updatingThemeSelection = true;
        ThemeBox.SelectedIndex = preference switch
        {
            ThemePreference.Light => 1,
            ThemePreference.Dark => 2,
            _ => 0,
        };
        _updatingThemeSelection = false;

        Dispatcher.UIThread.Post(UpdateActualTheme);
        return Task.CompletedTask;
    }

    private async void ThemeBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingThemeSelection || ViewModel is not { } viewModel)
        {
            return;
        }

        var preference = ThemeBox.SelectedIndex switch
        {
            1 => ThemePreference.Light,
            2 => ThemePreference.Dark,
            _ => ThemePreference.System,
        };
        await viewModel.SetThemeAsync(preference);
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e) => UpdateActualTheme();

    private void UpdateActualTheme()
    {
        if (ViewModel is { } viewModel)
        {
            viewModel.IsLightTheme = ActualThemeVariant == ThemeVariant.Light;
        }
    }

    private void FocusQuickConnect_Click(object? sender, RoutedEventArgs e)
    {
        QuickConnectBox.Focus();
        QuickConnectBox.SelectAll();
    }

    private void QuickConnectBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter
            && ViewModel is { } viewModel
            && viewModel.QuickConnectCommand.CanExecute(null))
        {
            viewModel.QuickConnectCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ProfileRow_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ConnectionProfile profile }
            && ViewModel is { } viewModel
            && viewModel.ConnectProfileCommand.CanExecute(profile))
        {
            viewModel.ConnectProfileCommand.Execute(profile);
            e.Handled = true;
        }
    }

    private void ProfilesListBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { SelectedProfile: { } profile } viewModel)
        {
            return;
        }

        if (e.Key == Key.Enter && viewModel.ConnectProfileCommand.CanExecute(profile))
        {
            viewModel.ConnectProfileCommand.Execute(profile);
            e.Handled = true;
        }
        else if (e.Key == Key.F2 && viewModel.EditProfileCommand.CanExecute(profile))
        {
            viewModel.EditProfileCommand.Execute(profile);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && viewModel.DeleteProfileCommand.CanExecute(profile))
        {
            viewModel.DeleteProfileCommand.Execute(profile);
            e.Handled = true;
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var commandModifier = OperatingSystem.IsMacOS()
            ? e.KeyModifiers.HasFlag(KeyModifiers.Meta)
            : e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (!commandModifier || !e.KeyModifiers.HasFlag(KeyModifiers.Shift) || ViewModel is not { } viewModel)
        {
            return;
        }

        if (e.Key == Key.N && viewModel.NewProfileCommand.CanExecute(null))
        {
            viewModel.NewProfileCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.W && viewModel.SelectedTab is { } tab
                 && viewModel.CloseTabCommand.CanExecute(tab))
        {
            viewModel.CloseTabCommand.Execute(tab);
            e.Handled = true;
        }
    }

    protected override async void OnClosed(EventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            await viewModel.DisposeAsync();
        }

        base.OnClosed(e);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_applicationCloseApproved
            && ViewModel?.ShouldConfirmApplicationClose == true)
        {
            e.Cancel = true;
            if (!_applicationClosePromptOpen)
            {
                _ = ConfirmApplicationCloseAsync();
            }

            return;
        }

        base.OnClosing(e);
    }

    private async Task ConfirmApplicationCloseAsync()
    {
        _applicationClosePromptOpen = true;
        try
        {
            var connectedCount = ViewModel?.Tabs.Count(tab => tab.IsConnected) ?? 0;
            var approved = await ConfirmationWindow.ShowAsync(
                this,
                "退出 MeowSSH",
                "断开所有 SSH 会话并退出？",
                $"仍有 {connectedCount} 个 SSH 会话处于连接状态。",
                "退出",
                true);
            if (approved)
            {
                _applicationCloseApproved = true;
                Close();
            }
        }
        finally
        {
            _applicationClosePromptOpen = false;
        }
    }
}
