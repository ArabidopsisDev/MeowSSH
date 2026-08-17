using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Security.Cryptography;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using MeowSSH.Infrastructure.Persistence;
using MeowSSH.Infrastructure.Portability;

namespace MeowSSH.App.ViewModels;

public partial class MainViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly IProfileStore _profileStore;
    private readonly IKnownHostStore _knownHostStore;
    private readonly ISecretStore _secretStore;
    private readonly ISshSessionFactory _sessionFactory;
    private readonly JsonSettingsStore _settingsStore;
    private readonly ProfileBundleService _profileBundleService;
    private AppSettings _settings = new();
    private bool _initialized;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ProfileFilterMode _currentProfileFilterMode = ProfileFilterMode.All;

    [ObservableProperty]
    private string _quickConnectText = string.Empty;

    [ObservableProperty]
    private ConnectionProfile? _selectedProfile;

    [ObservableProperty]
    private TerminalTabViewModel? _selectedTab;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isLightTheme;

    [ObservableProperty]
    private string _statusText = "就绪";

    public MainViewModel(
        IProfileStore profileStore,
        IKnownHostStore knownHostStore,
        ISecretStore secretStore,
        ISshSessionFactory sessionFactory,
        JsonSettingsStore settingsStore)
    {
        _profileStore = profileStore;
        _knownHostStore = knownHostStore;
        _secretStore = secretStore;
        _sessionFactory = sessionFactory;
        _settingsStore = settingsStore;
        _profileBundleService = new ProfileBundleService(profileStore);
        Tabs.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasTabs));
    }

    public ObservableCollection<ConnectionProfile> Profiles { get; } = new();

    public ObservableCollection<ConnectionProfile> VisibleProfiles { get; } = new();

    public ObservableCollection<ConnectionProfile> RecentProfiles { get; } = new();

    public ObservableCollection<TerminalTabViewModel> Tabs { get; } = new();

    public int TotalProfileCount => Profiles.Count;

    public int FavoriteProfileCount => Profiles.Count(profile => profile.IsFavorite);

    public int RecentProfileCount => Profiles.Count(profile => profile.LastConnectedAtUtc is not null);

    public bool HasRecentProfiles => RecentProfiles.Count > 0;

    public bool HasTabs => Tabs.Count > 0;

    public bool IsDarkTheme => !IsLightTheme;

    public bool ShowAppArtwork => _settings.ShowAppArtwork;

    public double AppArtworkOpacity => Math.Clamp(_settings.AppArtworkOpacity, 0, 1);

    public bool ShowTerminalArtwork => _settings.ShowTerminalArtwork;

    public double TerminalArtworkOpacity => Math.Clamp(_settings.TerminalArtworkOpacity, 0.015, 0.08);

    public string TerminalFontFamily => string.IsNullOrWhiteSpace(_settings.TerminalFontFamily)
        ? "Cascadia Mono"
        : _settings.TerminalFontFamily;

    public double TerminalFontSize => Math.Clamp(_settings.TerminalFontSize, 10, 24);

    public AppSettings CurrentSettings => _settings;

    public IKnownHostStore KnownHostStore => _knownHostStore;

    public bool IsSelectedTabConnected => SelectedTab?.IsConnected == true;

    public bool CanReconnectSelectedTab => SelectedTab?.CanReconnect == true;

    public bool ShouldConfirmApplicationClose =>
        _settings.ConfirmBeforeClosingConnectedSession && Tabs.Any(tab => tab.IsConnected);

    public ThemePreference Theme => _settings.Theme;

    public Func<ConnectionProfile?, bool, Task<ProfileEditorResult?>>? ShowProfileEditorAsync { get; set; }

    public Func<ConnectionProfile, Task<CredentialPromptResult?>>? ShowCredentialPromptAsync { get; set; }

    public Func<HostKeyPromptContext, Task<HostKeyDecision>>? ShowHostKeyPromptAsync { get; set; }

    public Func<ConnectionProfile, Task<bool>>? ConfirmDeleteProfileAsync { get; set; }

    public Func<TerminalTabViewModel, Task<bool>>? ConfirmCloseTabAsync { get; set; }

    public Func<ThemePreference, Task>? ThemeChangedAsync { get; set; }

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        IsBusy = true;
        try
        {
            _settings = await _settingsStore.LoadAsync().ConfigureAwait(true);
            OnPropertyChanged(nameof(ShowAppArtwork));
            OnPropertyChanged(nameof(AppArtworkOpacity));
            OnPropertyChanged(nameof(ShowTerminalArtwork));
            Profiles.Clear();
            foreach (var profile in await _profileStore.GetAllAsync().ConfigureAwait(true))
            {
                Profiles.Add(profile);
            }

            RefreshProfileDerivedState();
            if (ThemeChangedAsync is not null)
            {
                await ThemeChangedAsync(_settings.Theme).ConfigureAwait(true);
            }

            StatusText = Profiles.Count == 0 ? "尚未保存会话" : $"已加载 {Profiles.Count} 个会话";
        }
        catch (Exception exception)
        {
            StatusText = $"加载配置失败：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task SetThemeAsync(ThemePreference preference)
    {
        await ApplySettingsAsync(_settings with { Theme = preference }).ConfigureAwait(true);
    }

    public async Task ApplySettingsAsync(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
        await _settingsStore.SaveAsync(_settings).ConfigureAwait(true);
        OnPropertyChanged(nameof(CurrentSettings));
        OnPropertyChanged(nameof(ShowAppArtwork));
        OnPropertyChanged(nameof(AppArtworkOpacity));
        OnPropertyChanged(nameof(ShowTerminalArtwork));
        OnPropertyChanged(nameof(TerminalArtworkOpacity));
        OnPropertyChanged(nameof(TerminalFontFamily));
        OnPropertyChanged(nameof(TerminalFontSize));
        if (ThemeChangedAsync is not null)
        {
            await ThemeChangedAsync(_settings.Theme).ConfigureAwait(true);
        }
    }

    public Task ExportProfilesAsync(
        Stream destination,
        IReadOnlyCollection<Guid>? profileIds = null,
        CancellationToken cancellationToken = default) =>
        _profileBundleService.ExportAsync(destination, profileIds, cancellationToken);

    public async Task<ProfileBundleImportResult> ImportProfilesAsync(
        Stream source,
        CancellationToken cancellationToken = default)
    {
        var result = await _profileBundleService.ImportAsync(source, cancellationToken).ConfigureAwait(true);
        await ReloadProfilesAsync(cancellationToken).ConfigureAwait(true);
        if (result.ImportedProfileIds.Count > 0)
        {
            SelectedProfile = Profiles.FirstOrDefault(profile => result.ImportedProfileIds.Contains(profile.Id));
        }

        StatusText = result.SkippedCount == 0
            ? $"已导入 {result.ImportedCount} 个会话"
            : $"已导入 {result.ImportedCount} 个会话，跳过 {result.SkippedCount} 个重复项";
        return result;
    }

    public async Task ReloadProfilesAsync(CancellationToken cancellationToken = default)
    {
        var selectedId = SelectedProfile?.Id;
        Profiles.Clear();
        foreach (var profile in await _profileStore.GetAllAsync(cancellationToken).ConfigureAwait(true))
        {
            Profiles.Add(profile);
        }

        RefreshProfileDerivedState();
        SelectedProfile = selectedId is null
            ? SelectedProfile
            : VisibleProfiles.FirstOrDefault(profile => profile.Id == selectedId);
    }

    [RelayCommand]
    private async Task NewProfileAsync()
    {
        if (ShowProfileEditorAsync is null)
        {
            return;
        }

        var id = Guid.NewGuid();
        var draft = new ConnectionProfile
        {
            Id = id,
            Name = "新会话",
            Username = Environment.UserName,
            CredentialKey = $"meowssh/profile/{id:N}",
        };
        var result = await ShowProfileEditorAsync(draft, false).ConfigureAwait(true);
        await ApplyEditorResultAsync(result).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task EditProfileAsync(ConnectionProfile? profile)
    {
        if (profile is null || ShowProfileEditorAsync is null)
        {
            return;
        }

        var result = await ShowProfileEditorAsync(profile, false).ConfigureAwait(true);
        await ApplyEditorResultAsync(result).ConfigureAwait(true);
    }

    [RelayCommand]
    private void SetProfileFilter(ProfileFilterMode mode) => CurrentProfileFilterMode = mode;

    [RelayCommand]
    private async Task ToggleFavoriteProfileAsync(ConnectionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        var index = FindProfileIndex(profile.Id);
        if (index < 0)
        {
            return;
        }

        var updated = Profiles[index] with
        {
            IsFavorite = !Profiles[index].IsFavorite,
            UpdatedAtUtc = DateTimeOffset.UtcNow,
        };
        await _profileStore.SaveAsync(updated).ConfigureAwait(true);
        Profiles[index] = updated;
        RefreshProfileDerivedState();
        SelectedProfile = VisibleProfiles.FirstOrDefault(item => item.Id == updated.Id);
        StatusText = updated.IsFavorite
            ? $"已收藏会话 {updated.Name}"
            : $"已取消收藏 {updated.Name}";
    }

    [RelayCommand]
    private async Task DuplicateProfileAsync(ConnectionProfile? profile)
    {
        if (profile is null || FindProfileIndex(profile.Id) < 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var duplicate = profile with
        {
            Id = id,
            Name = CreateDuplicateName(profile),
            CredentialKey = $"meowssh/profile/{id:N}",
            IsFavorite = false,
            LastConnectedAtUtc = null,
            ConnectionCount = 0,
            Tags = new List<string>(profile.Tags),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        await _profileStore.SaveAsync(duplicate).ConfigureAwait(true);
        Profiles.Add(duplicate);
        CurrentProfileFilterMode = ProfileFilterMode.All;
        RefreshProfileDerivedState();
        SelectedProfile = duplicate;
        StatusText = $"已复制会话 {duplicate.Name}";
    }

    [RelayCommand]
    private async Task DeleteProfileAsync(ConnectionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        if (ConfirmDeleteProfileAsync is not null
            && !await ConfirmDeleteProfileAsync(profile).ConfigureAwait(true))
        {
            return;
        }

        await _profileStore.DeleteAsync(profile.Id).ConfigureAwait(true);
        Profiles.Remove(profile);
        if (SelectedProfile?.Id == profile.Id)
        {
            SelectedProfile = null;
        }
        if (!string.IsNullOrWhiteSpace(profile.CredentialKey))
        {
            await _secretStore.DeleteAsync(profile.CredentialKey).ConfigureAwait(true);
        }

        RefreshProfileDerivedState();
        StatusText = $"已删除会话 {profile.Name}";
    }

    [RelayCommand]
    private async Task QuickConnectAsync()
    {
        var profile = ParseQuickConnect(QuickConnectText);
        if (profile is null)
        {
            StatusText = "请输入 host、user@host:22 或 ssh://user@host:22";
            return;
        }

        if (ShowProfileEditorAsync is null)
        {
            return;
        }

        var result = await ShowProfileEditorAsync(profile, true).ConfigureAwait(true);
        await ApplyEditorResultAsync(result).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task ConnectProfileAsync(ConnectionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        string? secret = null;
        if (!string.IsNullOrWhiteSpace(profile.CredentialKey))
        {
            secret = await _secretStore.GetAsync(profile.CredentialKey).ConfigureAwait(true);
        }

        if (secret is null && ShowCredentialPromptAsync is not null)
        {
            var credential = await ShowCredentialPromptAsync(profile).ConfigureAwait(true);
            if (credential is null)
            {
                return;
            }

            secret = credential.Secret;
            if (credential.RememberForSession && !string.IsNullOrWhiteSpace(profile.CredentialKey))
            {
                await _secretStore.SetAsync(profile.CredentialKey, secret ?? string.Empty).ConfigureAwait(true);
            }
        }

        await ConnectAsync(profile, secret).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task CloseTabAsync(TerminalTabViewModel? tab)
    {
        if (tab is null)
        {
            return;
        }

        if (tab.IsConnected
            && _settings.ConfirmBeforeClosingConnectedSession
            && ConfirmCloseTabAsync is not null
            && !await ConfirmCloseTabAsync(tab).ConfigureAwait(true))
        {
            return;
        }

        tab.PropertyChanged -= OnTerminalTabPropertyChanged;
        Tabs.Remove(tab);
        if (ReferenceEquals(SelectedTab, tab))
        {
            SelectedTab = Tabs.LastOrDefault();
        }

        await tab.DisposeAsync().ConfigureAwait(true);
        StatusText = HasTabs ? SelectedTab?.StatusText ?? "就绪" : "没有打开的会话";
    }

    [RelayCommand]
    private async Task DisconnectTabAsync(TerminalTabViewModel? tab)
    {
        if (tab is not null)
        {
            await tab.DisconnectAsync().ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private async Task ReconnectTabAsync(TerminalTabViewModel? tab)
    {
        if (tab is null || !tab.CanReconnect)
        {
            return;
        }

        var profile = tab.Profile;
        tab.PropertyChanged -= OnTerminalTabPropertyChanged;
        Tabs.Remove(tab);
        if (ReferenceEquals(SelectedTab, tab))
        {
            SelectedTab = Tabs.LastOrDefault();
        }

        await tab.DisposeAsync().ConfigureAwait(true);
        await ConnectProfileAsync(profile).ConfigureAwait(true);
    }

    partial void OnSearchTextChanged(string value) => RefreshVisibleProfiles();

    partial void OnCurrentProfileFilterModeChanged(ProfileFilterMode value) => RefreshVisibleProfiles();

    partial void OnIsLightThemeChanged(bool value) => OnPropertyChanged(nameof(IsDarkTheme));

    partial void OnSelectedTabChanged(TerminalTabViewModel? value)
    {
        OnPropertyChanged(nameof(IsSelectedTabConnected));
        OnPropertyChanged(nameof(CanReconnectSelectedTab));
        StatusText = value is null
            ? "没有打开的会话"
            : $"{value.StatusText} · {value.Profile.Username}@{value.Profile.Host}:{value.Profile.Port}";
    }

    private async Task ApplyEditorResultAsync(ProfileEditorResult? result)
    {
        if (result is null)
        {
            return;
        }

        var profile = result.Profile with
        {
            Name = string.IsNullOrWhiteSpace(result.Profile.Name) ? result.Profile.Host : result.Profile.Name,
            CredentialKey = string.IsNullOrWhiteSpace(result.Profile.CredentialKey)
                ? $"meowssh/profile/{result.Profile.Id:N}"
                : result.Profile.CredentialKey,
            UpdatedAtUtc = DateTimeOffset.UtcNow,
        };

        if (result.SaveProfile)
        {
            await _profileStore.SaveAsync(profile).ConfigureAwait(true);
            var existing = Profiles.FirstOrDefault(item => item.Id == profile.Id);
            if (existing is not null)
            {
                var index = Profiles.IndexOf(existing);
                Profiles[index] = profile;
            }
            else
            {
                Profiles.Insert(0, profile);
            }

            RefreshProfileDerivedState();
        }

        if (result.RememberForSession && !string.IsNullOrWhiteSpace(profile.CredentialKey))
        {
            await _secretStore.SetAsync(profile.CredentialKey, result.Secret ?? string.Empty).ConfigureAwait(true);
        }

        if (result.ConnectAfterSave)
        {
            await ConnectAsync(profile, result.Secret).ConfigureAwait(true);
        }
    }

    private async Task ConnectAsync(ConnectionProfile profile, string? secret)
    {
        var tab = new TerminalTabViewModel(profile, _settings.TerminalScrollbackLines);
        tab.PropertyChanged += OnTerminalTabPropertyChanged;
        Tabs.Add(tab);
        SelectedTab = tab;
        StatusText = $"正在连接 {profile.Host}…";
        var connectionToken = tab.LifetimeToken;

        try
        {
            var session = await _sessionFactory.ConnectAsync(
                profile,
                secret,
                ConfirmHostKeyAsync,
                connectionToken).ConfigureAwait(true);
            try
            {
                await tab.AttachAsync(session, connectionToken).ConfigureAwait(true);
            }
            catch
            {
                await session.DisposeAsync().ConfigureAwait(true);
                throw;
            }

            StatusText = $"已连接 · {profile.Username}@{profile.Host}:{profile.Port}";
            await RecordSuccessfulConnectionAsync(profile).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (connectionToken.IsCancellationRequested)
        {
            if (Tabs.Contains(tab))
            {
                tab.MarkFaulted(new OperationCanceledException("连接已取消。"));
                StatusText = $"连接已取消 · {profile.Host}";
            }
        }
        catch (Exception exception)
        {
            if (Tabs.Contains(tab))
            {
                tab.MarkFaulted(exception);
                StatusText = $"连接失败 · {profile.Host}";
            }
        }
    }

    private async Task RecordSuccessfulConnectionAsync(ConnectionProfile connectedProfile)
    {
        var index = FindProfileIndex(connectedProfile.Id);
        if (index < 0)
        {
            return;
        }

        var savedProfile = Profiles[index];
        var updated = savedProfile with
        {
            LastConnectedAtUtc = DateTimeOffset.UtcNow,
            ConnectionCount = savedProfile.ConnectionCount == int.MaxValue
                ? int.MaxValue
                : savedProfile.ConnectionCount + 1,
        };

        try
        {
            await _profileStore.SaveAsync(updated).ConfigureAwait(true);
        }
        catch
        {
            // A connected terminal must remain usable even if optional usage metadata
            // cannot be persisted. The next successful connection will retry it.
            return;
        }

        Profiles[index] = updated;
        RefreshProfileDerivedState();
    }

    private void OnTerminalTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not TerminalTabViewModel tab
            || !ReferenceEquals(tab, SelectedTab)
            || e.PropertyName is not (nameof(TerminalTabViewModel.StatusText)
                or nameof(TerminalTabViewModel.State)))
        {
            return;
        }

        StatusText = $"{tab.StatusText} · {tab.Profile.Username}@{tab.Profile.Host}:{tab.Profile.Port}";
        OnPropertyChanged(nameof(IsSelectedTabConnected));
        OnPropertyChanged(nameof(CanReconnectSelectedTab));
    }

    private async ValueTask<HostKeyDecision> ConfirmHostKeyAsync(
        HostKeyInfo presented,
        CancellationToken cancellationToken)
    {
        var existing = await _knownHostStore.GetAsync(
            presented.Host,
            presented.Port,
            presented.KeyAlgorithm,
            cancellationToken).ConfigureAwait(false);

        if (existing is not null && KeysEqual(existing.PublicKeyBase64, presented.PublicKeyBase64))
        {
            return HostKeyDecision.TrustOnce;
        }

        if (ShowHostKeyPromptAsync is null)
        {
            return HostKeyDecision.Reject;
        }

        var completion = new TaskCompletionSource<HostKeyDecision>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                completion.TrySetResult(await ShowHostKeyPromptAsync(
                    new HostKeyPromptContext(presented, existing, existing is not null)).ConfigureAwait(true));
            }
            catch
            {
                completion.TrySetResult(HostKeyDecision.Reject);
            }
        });

        var decision = await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (decision == HostKeyDecision.TrustAndStore)
        {
            await _knownHostStore.SaveAsync(new KnownHostRecord
            {
                Id = existing?.Id ?? Guid.NewGuid(),
                Host = presented.Host,
                Port = presented.Port,
                KeyAlgorithm = presented.KeyAlgorithm,
                PublicKeyBase64 = presented.PublicKeyBase64,
                FingerprintSha256 = presented.FingerprintSha256,
                FirstSeenAtUtc = existing?.FirstSeenAtUtc ?? DateTimeOffset.UtcNow,
                LastSeenAtUtc = DateTimeOffset.UtcNow,
            }, cancellationToken).ConfigureAwait(false);
        }

        return decision;
    }

    private void RefreshProfileDerivedState()
    {
        OnPropertyChanged(nameof(TotalProfileCount));
        OnPropertyChanged(nameof(FavoriteProfileCount));
        OnPropertyChanged(nameof(RecentProfileCount));

        RecentProfiles.Clear();
        foreach (var profile in SortProfiles(
                     Profiles.Where(profile => profile.LastConnectedAtUtc is not null)))
        {
            RecentProfiles.Add(profile);
        }

        OnPropertyChanged(nameof(HasRecentProfiles));

        RefreshVisibleProfiles();
    }

    private void RefreshVisibleProfiles()
    {
        var selectedId = SelectedProfile?.Id;
        var query = SearchText.Trim();
        IEnumerable<ConnectionProfile> filtered = CurrentProfileFilterMode switch
        {
            ProfileFilterMode.Favorites => Profiles.Where(profile => profile.IsFavorite),
            ProfileFilterMode.Recent => Profiles.Where(profile => profile.LastConnectedAtUtc is not null),
            _ => Profiles,
        };

        if (!string.IsNullOrEmpty(query))
        {
            filtered = filtered.Where(profile =>
                profile.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                || profile.Host.Contains(query, StringComparison.OrdinalIgnoreCase)
                || profile.Username.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (profile.Description?.Contains(query, StringComparison.CurrentCultureIgnoreCase) ?? false)
                || profile.Tags.Any(tag => tag.Contains(query, StringComparison.CurrentCultureIgnoreCase)));
        }

        VisibleProfiles.Clear();
        foreach (var profile in SortProfiles(filtered))
        {
            VisibleProfiles.Add(profile);
        }

        SelectedProfile = selectedId is null
            ? null
            : VisibleProfiles.FirstOrDefault(profile => profile.Id == selectedId);
    }

    private static IOrderedEnumerable<ConnectionProfile> SortProfiles(
        IEnumerable<ConnectionProfile> profiles) =>
        profiles
            .OrderByDescending(profile => profile.IsFavorite)
            .ThenByDescending(profile => profile.LastConnectedAtUtc)
            .ThenBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase);

    private int FindProfileIndex(Guid id)
    {
        for (var index = 0; index < Profiles.Count; index++)
        {
            if (Profiles[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }

    private string CreateDuplicateName(ConnectionProfile profile)
    {
        var sourceName = string.IsNullOrWhiteSpace(profile.Name) ? profile.Host : profile.Name;
        var baseName = sourceName + " 副本";
        var candidate = baseName;
        for (var suffix = 2;
             Profiles.Any(item => string.Equals(
                 item.Name,
                 candidate,
                 StringComparison.CurrentCultureIgnoreCase));
             suffix++)
        {
            candidate = $"{baseName} {suffix}";
        }

        return candidate;
    }

    private static ConnectionProfile? ParseQuickConnect(string input)
    {
        var value = input.Trim();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!value.Contains("://", StringComparison.Ordinal))
        {
            value = "ssh://" + value;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, "ssh", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(uri.Host))
        {
            return null;
        }

        var username = string.IsNullOrWhiteSpace(uri.UserInfo)
            ? Environment.UserName
            : Uri.UnescapeDataString(uri.UserInfo.Split(':', 2)[0]);
        var port = uri.IsDefaultPort ? 22 : uri.Port;
        var id = Guid.NewGuid();
        return new ConnectionProfile
        {
            Id = id,
            Name = uri.Host,
            Host = uri.Host,
            Port = port,
            Username = username,
            CredentialKey = $"meowssh/profile/{id:N}",
        };
    }

    private static bool KeysEqual(string left, string right)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(left),
                Convert.FromBase64String(right));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var tab in Tabs.ToArray())
        {
            tab.PropertyChanged -= OnTerminalTabPropertyChanged;
            await tab.DisposeAsync().ConfigureAwait(false);
        }

        Tabs.Clear();
    }
}
