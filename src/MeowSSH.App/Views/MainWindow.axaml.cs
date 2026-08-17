using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;
using MeowSSH.Infrastructure.Portability;

namespace MeowSSH.App.Views;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType ProfileBundleFileType = new("MeowSSH 会话包")
    {
        Patterns = new[] { "*.meowssh.json", "*.json" },
        MimeTypes = new[] { "application/json" },
    };

    private bool _applicationCloseApproved;
    private bool _applicationClosePromptOpen;
    private bool _commandPaletteOpen;
    private bool _sidebarVisible = true;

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
        SyncProfileFilterButtons(viewModel.CurrentProfileFilterMode);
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

        Dispatcher.UIThread.Post(UpdateActualTheme);
        return Task.CompletedTask;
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
        ShowSidebar();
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

    private void ProfileFilter_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var mode = sender switch
        {
            ToggleButton button when ReferenceEquals(button, FavoriteProfilesFilter) => ProfileFilterMode.Favorites,
            ToggleButton button when ReferenceEquals(button, RecentProfilesFilter) => ProfileFilterMode.Recent,
            _ => ProfileFilterMode.All,
        };
        if (viewModel.SetProfileFilterCommand.CanExecute(mode))
        {
            viewModel.SetProfileFilterCommand.Execute(mode);
        }

        SyncProfileFilterButtons(mode);
    }

    private void SyncProfileFilterButtons(ProfileFilterMode mode)
    {
        AllProfilesFilter.IsChecked = mode == ProfileFilterMode.All;
        FavoriteProfilesFilter.IsChecked = mode == ProfileFilterMode.Favorites;
        RecentProfilesFilter.IsChecked = mode == ProfileFilterMode.Recent;
    }

    private void ProfileConnectMenu_Click(object? sender, RoutedEventArgs e) =>
        ExecuteProfileCommand(sender, ViewModel?.ConnectProfileCommand);

    private void ProfileEditMenu_Click(object? sender, RoutedEventArgs e) =>
        ExecuteProfileCommand(sender, ViewModel?.EditProfileCommand);

    private void ProfileDuplicateMenu_Click(object? sender, RoutedEventArgs e) =>
        ExecuteProfileCommand(sender, ViewModel?.DuplicateProfileCommand);

    private void ProfileFavoriteMenu_Click(object? sender, RoutedEventArgs e) =>
        ExecuteProfileCommand(sender, ViewModel?.ToggleFavoriteProfileCommand);

    private void ProfileDeleteMenu_Click(object? sender, RoutedEventArgs e) =>
        ExecuteProfileCommand(sender, ViewModel?.DeleteProfileCommand);

    private async void ProfileCopyAddressMenu_Click(object? sender, RoutedEventArgs e)
    {
        if (GetProfile(sender) is not { } profile)
        {
            return;
        }

        var clipboard = Clipboard;
        if (clipboard is null)
        {
            if (ViewModel is { } unavailableViewModel)
            {
                unavailableViewModel.StatusText = "当前平台无法访问剪贴板";
            }

            return;
        }

        var address = $"ssh://{Uri.EscapeDataString(profile.Username)}@{profile.Host}:{profile.Port}";
        await clipboard.SetTextAsync(address);
        await clipboard.FlushAsync();
        if (ViewModel is { } viewModel)
        {
            viewModel.StatusText = $"已复制 {profile.Name} 的 SSH 地址";
        }
    }

    private static ConnectionProfile? GetProfile(object? sender) =>
        sender is Control { DataContext: ConnectionProfile profile } ? profile : null;

    private static void ExecuteProfileCommand(
        object? sender,
        System.Windows.Input.ICommand? command)
    {
        var profile = GetProfile(sender);
        if (profile is not null && command?.CanExecute(profile) == true)
        {
            command.Execute(profile);
        }
    }

    private void ToggleSidebar_Click(object? sender, RoutedEventArgs e) => ToggleSidebar();

    private void ToggleSidebar()
    {
        _sidebarVisible = !_sidebarVisible;
        ApplySidebarVisibility();
    }

    private void ShowSidebar()
    {
        if (_sidebarVisible)
        {
            return;
        }

        _sidebarVisible = true;
        ApplySidebarVisibility();
    }

    private void ApplySidebarVisibility()
    {
        var width = _sidebarVisible ? new GridLength(276) : new GridLength(0);
        HeaderLayout.ColumnDefinitions[0].Width = width;
        BodyLayout.ColumnDefinitions[0].Width = width;
        HeaderSidebar.IsVisible = _sidebarVisible;
        SidebarPanel.IsVisible = _sidebarVisible;
    }

    private async void OpenCommandPalette_Click(object? sender, RoutedEventArgs e) =>
        await OpenCommandPaletteAsync();

    private async Task OpenCommandPaletteAsync()
    {
        if (_commandPaletteOpen || ViewModel is not { } viewModel)
        {
            return;
        }

        _commandPaletteOpen = true;
        try
        {
            var item = await CommandPaletteWindow.ShowAsync(this, BuildCommandPaletteItems(viewModel));
            if (item is not null)
            {
                await ExecutePaletteItemAsync(item, viewModel);
            }
        }
        finally
        {
            _commandPaletteOpen = false;
        }
    }

    private IReadOnlyList<CommandPaletteItem> BuildCommandPaletteItems(MainViewModel viewModel)
    {
        var items = new List<CommandPaletteItem>
        {
            new(CommandPaletteAction.NewProfile, "新建 SSH 会话", "会话", Shortcut: "Ctrl Shift N", Keywords: "new connection"),
            new(CommandPaletteAction.FocusQuickConnect, "快速连接", "会话", Shortcut: "Ctrl L", Keywords: "host ssh"),
            new(CommandPaletteAction.FocusSessionSearch, "搜索会话库", "导航", Keywords: "filter profile"),
            new(CommandPaletteAction.ToggleSidebar, _sidebarVisible ? "隐藏会话侧栏" : "显示会话侧栏", "视图", Shortcut: "Ctrl B"),
            new(CommandPaletteAction.ImportProfiles, "导入 MeowSSH 会话包", "数据", Keywords: "import json backup"),
            new(CommandPaletteAction.ExportProfiles, "导出无凭据会话包", "数据", Keywords: "export json backup"),
            new(CommandPaletteAction.OpenKnownHosts, "管理已知主机", "安全", Keywords: "fingerprint known hosts key"),
            new(CommandPaletteAction.OpenSettings, "打开设置", "首选项", Shortcut: "Ctrl ,", Keywords: "appearance terminal"),
            new(CommandPaletteAction.ThemeSystem, "主题：跟随系统", "外观", Keywords: "theme system"),
            new(CommandPaletteAction.ThemeLight, "主题：白天", "外观", Keywords: "theme light day"),
            new(CommandPaletteAction.ThemeDark, "主题：夜晚", "外观", Keywords: "theme dark night"),
        };

        if (viewModel.SelectedProfile is { } selectedProfile)
        {
            items.Add(new(CommandPaletteAction.EditProfile, $"编辑：{selectedProfile.Name}", "所选会话", Profile: selectedProfile));
            items.Add(new(CommandPaletteAction.DuplicateProfile, $"复制：{selectedProfile.Name}", "所选会话", Profile: selectedProfile));
            items.Add(new(CommandPaletteAction.ToggleFavoriteProfile,
                selectedProfile.IsFavorite ? $"取消收藏：{selectedProfile.Name}" : $"收藏：{selectedProfile.Name}",
                "所选会话", Profile: selectedProfile));
        }

        if (viewModel.SelectedTab is { } selectedTab)
        {
            items.Add(new(CommandPaletteAction.SearchTerminal, $"搜索终端：{selectedTab.Title}", "当前终端",
                Shortcut: "Ctrl F", Keywords: "find history output"));
            if (selectedTab.IsConnected)
            {
                items.Add(new(CommandPaletteAction.DisconnectSelectedTab, $"断开：{selectedTab.Title}", "当前终端"));
            }
            if (selectedTab.CanReconnect)
            {
                items.Add(new(CommandPaletteAction.ReconnectSelectedTab, $"重新连接：{selectedTab.Title}", "当前终端"));
            }
            items.Add(new(CommandPaletteAction.CloseSelectedTab, $"关闭标签：{selectedTab.Title}", "当前终端", Shortcut: "Ctrl Shift W"));
        }

        items.AddRange(viewModel.Profiles
            .OrderByDescending(profile => profile.IsFavorite)
            .ThenByDescending(profile => profile.LastConnectedAtUtc)
            .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(profile => new CommandPaletteItem(
                CommandPaletteAction.ConnectProfile,
                $"连接：{profile.Name}",
                "会话",
                $"{profile.Username}@{profile.Host}:{profile.Port}",
                Keywords: string.Join(' ', profile.Tags),
                Profile: profile)));
        return items;
    }

    private async Task ExecutePaletteItemAsync(CommandPaletteItem item, MainViewModel viewModel)
    {
        switch (item.Action)
        {
            case CommandPaletteAction.NewProfile:
                viewModel.NewProfileCommand.Execute(null);
                break;
            case CommandPaletteAction.FocusSessionSearch:
                ShowSidebar();
                SessionSearchBox.Focus();
                SessionSearchBox.SelectAll();
                break;
            case CommandPaletteAction.FocusQuickConnect:
                FocusQuickConnect_Click(null, new RoutedEventArgs());
                break;
            case CommandPaletteAction.OpenSettings:
                await OpenSettingsAsync();
                break;
            case CommandPaletteAction.OpenKnownHosts:
                await KnownHostManagerWindow.ShowAsync(this, viewModel.KnownHostStore);
                break;
            case CommandPaletteAction.ImportProfiles:
                await ImportProfilesAsync();
                break;
            case CommandPaletteAction.ExportProfiles:
                await ExportProfilesAsync();
                break;
            case CommandPaletteAction.ToggleSidebar:
                ToggleSidebar();
                break;
            case CommandPaletteAction.SearchTerminal:
                OpenTerminalSearch();
                break;
            case CommandPaletteAction.ConnectProfile:
                Execute(viewModel.ConnectProfileCommand, item.Profile);
                break;
            case CommandPaletteAction.EditProfile:
                Execute(viewModel.EditProfileCommand, item.Profile);
                break;
            case CommandPaletteAction.DuplicateProfile:
                Execute(viewModel.DuplicateProfileCommand, item.Profile);
                break;
            case CommandPaletteAction.ToggleFavoriteProfile:
                Execute(viewModel.ToggleFavoriteProfileCommand, item.Profile);
                break;
            case CommandPaletteAction.DisconnectSelectedTab:
                Execute(viewModel.DisconnectTabCommand, viewModel.SelectedTab);
                break;
            case CommandPaletteAction.ReconnectSelectedTab:
                Execute(viewModel.ReconnectTabCommand, viewModel.SelectedTab);
                break;
            case CommandPaletteAction.CloseSelectedTab:
                Execute(viewModel.CloseTabCommand, viewModel.SelectedTab);
                break;
            case CommandPaletteAction.ThemeSystem:
                await viewModel.SetThemeAsync(ThemePreference.System);
                break;
            case CommandPaletteAction.ThemeLight:
                await viewModel.SetThemeAsync(ThemePreference.Light);
                break;
            case CommandPaletteAction.ThemeDark:
                await viewModel.SetThemeAsync(ThemePreference.Dark);
                break;
        }
    }

    private static void Execute(System.Windows.Input.ICommand command, object? parameter)
    {
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }
    }

    private async void OpenSettings_Click(object? sender, RoutedEventArgs e) => await OpenSettingsAsync();

    private async Task OpenSettingsAsync()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var settings = await SettingsWindow.ShowAsync(this, viewModel.CurrentSettings);
        if (settings is not null)
        {
            await viewModel.ApplySettingsAsync(settings);
            viewModel.StatusText = "设置已保存";
        }
    }

    private async void ImportProfiles_Click(object? sender, RoutedEventArgs e) => await ImportProfilesAsync();

    private async Task ImportProfilesAsync()
    {
        if (ViewModel is not { } viewModel)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "导入 MeowSSH 会话包",
            AllowMultiple = false,
            FileTypeFilter = new[] { ProfileBundleFileType },
        });
        if (files.Count == 0)
        {
            return;
        }

        try
        {
            await using var stream = await files[0].OpenReadAsync();
            await viewModel.ImportProfilesAsync(stream);
        }
        catch (ProfileBundleException exception)
        {
            viewModel.StatusText = $"导入失败：{exception.Message}";
            await ConfirmationWindow.ShowAsync(
                this, "无法导入会话", "会话包无效或不受支持", exception.Message, "关闭", false);
        }
        catch (Exception exception)
        {
            viewModel.StatusText = $"导入失败：{exception.Message}";
        }
    }

    private async void ExportProfiles_Click(object? sender, RoutedEventArgs e) => await ExportProfilesAsync();

    private async Task ExportProfilesAsync()
    {
        if (ViewModel is not { } viewModel || viewModel.Profiles.Count == 0)
        {
            if (ViewModel is { } emptyViewModel)
            {
                emptyViewModel.StatusText = "没有可导出的已保存会话";
            }
            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出无凭据会话包",
            SuggestedFileName = $"meowssh-profiles-{DateTime.Now:yyyyMMdd}.meowssh.json",
            DefaultExtension = "json",
            FileTypeChoices = new[] { ProfileBundleFileType },
            ShowOverwritePrompt = true,
        });
        if (file is null)
        {
            return;
        }

        try
        {
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await viewModel.ExportProfilesAsync(stream);
            viewModel.StatusText = $"已导出 {viewModel.Profiles.Count} 个会话（不含凭据）";
        }
        catch (Exception exception)
        {
            viewModel.StatusText = $"导出失败：{exception.Message}";
        }
    }

    private async void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var commandModifier = OperatingSystem.IsMacOS()
            ? e.KeyModifiers.HasFlag(KeyModifiers.Meta)
            : e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (!commandModifier || ViewModel is not { } viewModel)
        {
            return;
        }

        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (e.Key == Key.K || (e.Key == Key.P && shift))
        {
            e.Handled = true;
            await OpenCommandPaletteAsync();
        }
        else if (e.Key == Key.F && !shift && viewModel.SelectedTab is not null)
        {
            OpenTerminalSearch();
            e.Handled = true;
        }
        else if (e.Key == Key.B && !shift)
        {
            ToggleSidebar();
            e.Handled = true;
        }
        else if (e.Key == Key.OemComma && !shift)
        {
            e.Handled = true;
            await OpenSettingsAsync();
        }
        else if (e.Key == Key.N && shift && viewModel.NewProfileCommand.CanExecute(null))
        {
            viewModel.NewProfileCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.W && shift && viewModel.SelectedTab is { } tab
                 && viewModel.CloseTabCommand.CanExecute(tab))
        {
            viewModel.CloseTabCommand.Execute(tab);
            e.Handled = true;
        }
    }

    private void OpenTerminalSearch()
    {
        if (ViewModel?.SelectedTab is not { } tab)
        {
            return;
        }

        tab.OpenSearchCommand.Execute(null);
        Dispatcher.UIThread.Post(() =>
        {
            TerminalSearchBox.Focus();
            TerminalSearchBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void TerminalSearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel?.SelectedTab is not { } tab)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            tab.CloseSearchCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            var command = e.KeyModifiers.HasFlag(KeyModifiers.Shift)
                ? tab.PreviousSearchMatchCommand
                : tab.NextSearchMatchCommand;
            command.Execute(null);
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
        if (!_applicationCloseApproved && ViewModel?.ShouldConfirmApplicationClose == true)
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
