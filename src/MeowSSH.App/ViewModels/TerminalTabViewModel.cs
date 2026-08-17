using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MeowSSH.Core.Abstractions;
using MeowSSH.Core.Models;
using MeowSSH.Core.Terminal;

namespace MeowSSH.App.ViewModels;

public partial class TerminalTabViewModel : ViewModelBase, IAsyncDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TerminalByteDecoder _decoder;
    private Task? _readerTask;
    private int _disposeStarted;
    private long _searchRevision = -1;
    private bool _searchResultIsTruncated;

    [ObservableProperty]
    private ISshSession? _session;

    [ObservableProperty]
    private SessionConnectionState _state = SessionConnectionState.Connecting;

    [ObservableProperty]
    private string _statusText = "正在连接";

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _isSearchOpen;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _searchCaseSensitive;

    [ObservableProperty]
    private IReadOnlyList<TerminalSearchMatch> _searchMatches = Array.Empty<TerminalSearchMatch>();

    [ObservableProperty]
    private TerminalSearchMatch? _activeSearchMatch;

    [ObservableProperty]
    private int _activeSearchIndex = -1;

    public TerminalTabViewModel(ConnectionProfile profile, int scrollbackLines)
    {
        Profile = profile;
        Buffer = new TerminalBuffer(120, 36, Math.Clamp(scrollbackLines, 500, 100_000));
        _decoder = new TerminalByteDecoder(Buffer, ResolveEncoding(profile.EncodingName));
        Buffer.Write($"\u001b[38;5;213mMeowSSH\u001b[0m 正在连接到 {profile.Username}@{profile.Host}:{profile.Port} …\r\n");
    }

    public ConnectionProfile Profile { get; }

    public string Title => string.IsNullOrWhiteSpace(Profile.Name) ? Profile.Host : Profile.Name;

    public TerminalBuffer Buffer { get; }

    public CancellationToken LifetimeToken => _lifetime.Token;

    public bool IsConnected => State == SessionConnectionState.Connected;

    public bool CanReconnect => State is SessionConnectionState.Disconnected or SessionConnectionState.Faulted;

    public string SearchSummary
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SearchQuery))
            {
                return "输入内容以搜索";
            }

            if (SearchMatches.Count == 0)
            {
                return "无匹配";
            }

            var suffix = _searchResultIsTruncated ? "+" : string.Empty;
            return $"{ActiveSearchIndex + 1} / {SearchMatches.Count}{suffix}";
        }
    }

    public Task AttachAsync(ISshSession session, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Session = session;
        State = session.State;
        StatusText = GetStateText(State);
        session.StateChanged += OnSessionStateChanged;
        Buffer.Write("\r\n\u001b[38;5;114m[连接已建立]\u001b[0m\r\n");

        _readerTask = Task.Run(ReadLoopAsync);
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(CanReconnect));
        return Task.CompletedTask;
    }

    public void MarkFaulted(Exception exception)
    {
        State = SessionConnectionState.Faulted;
        StatusText = "连接失败";
        ErrorMessage = SanitizeError(exception);
        Buffer.Write($"\r\n\u001b[38;5;203m[连接失败] {ErrorMessage}\u001b[0m\r\n");
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(CanReconnect));
    }

    public async Task DisconnectAsync()
    {
        if (Session is not null)
        {
            await Session.DisconnectAsync().ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private void OpenSearch()
    {
        IsSearchOpen = true;
        RefreshSearch(preserveActiveMatch: true);
    }

    [RelayCommand]
    private void CloseSearch()
    {
        IsSearchOpen = false;
        SearchMatches = Array.Empty<TerminalSearchMatch>();
        ActiveSearchMatch = null;
        ActiveSearchIndex = -1;
        _searchRevision = -1;
        _searchResultIsTruncated = false;
        OnPropertyChanged(nameof(SearchSummary));
    }

    [RelayCommand]
    private void NextSearchMatch()
    {
        EnsureSearchIsCurrent();
        if (SearchMatches.Count == 0)
        {
            return;
        }

        SetActiveSearchIndex((ActiveSearchIndex + 1) % SearchMatches.Count);
    }

    [RelayCommand]
    private void PreviousSearchMatch()
    {
        EnsureSearchIsCurrent();
        if (SearchMatches.Count == 0)
        {
            return;
        }

        SetActiveSearchIndex((ActiveSearchIndex - 1 + SearchMatches.Count) % SearchMatches.Count);
    }

    partial void OnSearchQueryChanged(string value) => RefreshSearch();

    partial void OnSearchCaseSensitiveChanged(bool value) => RefreshSearch();

    private void EnsureSearchIsCurrent()
    {
        if (_searchRevision != Buffer.Revision)
        {
            RefreshSearch(preserveActiveMatch: true);
        }
    }

    private void RefreshSearch(bool preserveActiveMatch = false)
    {
        var previousMatch = preserveActiveMatch ? ActiveSearchMatch : null;
        var result = Buffer.Search(SearchQuery, SearchCaseSensitive);
        SearchMatches = result.Matches;
        _searchRevision = result.Revision;
        _searchResultIsTruncated = result.IsTruncated;

        var index = previousMatch is { } match ? IndexOf(SearchMatches, match) : -1;
        SetActiveSearchIndex(index >= 0 ? index : SearchMatches.Count > 0 ? 0 : -1);
    }

    private void SetActiveSearchIndex(int index)
    {
        ActiveSearchIndex = index;
        ActiveSearchMatch = index >= 0 && index < SearchMatches.Count
            ? SearchMatches[index]
            : null;
        OnPropertyChanged(nameof(SearchSummary));
    }

    private static int IndexOf(IReadOnlyList<TerminalSearchMatch> matches, TerminalSearchMatch match)
    {
        for (var index = 0; index < matches.Count; index++)
        {
            if (matches[index] == match)
            {
                return index;
            }
        }

        return -1;
    }

    private async Task ReadLoopAsync()
    {
        try
        {
            if (Session is null)
            {
                return;
            }

            await foreach (var chunk in Session.ReadOutputAsync(_lifetime.Token).ConfigureAwait(false))
            {
                _decoder.Write(chunk);
            }

            _decoder.Flush();
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Buffer.Write($"\r\n\u001b[38;5;203m[读取中断] {SanitizeError(exception)}\u001b[0m\r\n");
        }
    }

    private void OnSessionStateChanged(object? sender, SessionStateChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            State = e.CurrentState;
            StatusText = GetStateText(e.CurrentState);
            ErrorMessage = e.CurrentState == SessionConnectionState.Faulted ? e.Reason : null;
            OnPropertyChanged(nameof(IsConnected));
            OnPropertyChanged(nameof(CanReconnect));

            if (e.CurrentState is SessionConnectionState.Disconnected or SessionConnectionState.Faulted)
            {
                var reason = string.IsNullOrWhiteSpace(e.Reason) ? string.Empty : $"：{e.Reason}";
                Buffer.Write($"\r\n\u001b[38;5;215m[连接已断开{reason}]\u001b[0m\r\n");
            }
        });
    }

    private static Encoding ResolveEncoding(string? name)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try
        {
            return Encoding.GetEncoding(string.IsNullOrWhiteSpace(name) ? "utf-8" : name);
        }
        catch (ArgumentException)
        {
            return Encoding.UTF8;
        }
    }

    private static string GetStateText(SessionConnectionState state) => state switch
    {
        SessionConnectionState.Connecting => "正在连接",
        SessionConnectionState.AwaitingHostKeyDecision => "等待主机密钥确认",
        SessionConnectionState.Authenticating => "正在认证",
        SessionConnectionState.Connected => "SSH 已连接",
        SessionConnectionState.Reconnecting => "正在重连",
        SessionConnectionState.Disconnecting => "正在断开",
        SessionConnectionState.Disconnected => "已断开",
        SessionConnectionState.Faulted => "连接错误",
        _ => state.ToString(),
    };

    private static string SanitizeError(Exception exception)
    {
        var message = exception.Message.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return message.Length > 260 ? message[..260] + "…" : message;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            return;
        }

        _lifetime.Cancel();

        if (Session is not null)
        {
            Session.StateChanged -= OnSessionStateChanged;
            await Session.DisposeAsync().ConfigureAwait(false);
        }

        if (_readerTask is not null)
        {
            try
            {
                await _readerTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception) when (_lifetime.IsCancellationRequested)
            {
            }
        }

        _lifetime.Dispose();
    }
}
