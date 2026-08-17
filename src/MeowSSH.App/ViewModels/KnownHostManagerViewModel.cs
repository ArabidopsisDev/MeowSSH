using System.Collections.ObjectModel;
using MeowSSH.Core.Abstractions;

namespace MeowSSH.App.ViewModels;

public sealed class KnownHostManagerViewModel : ViewModelBase
{
    private readonly List<KnownHostListItemViewModel> _allHosts = new();
    private readonly IKnownHostStore _store;
    private string _errorMessage = string.Empty;
    private bool _isBusy;
    private string _query = string.Empty;
    private KnownHostListItemViewModel? _selectedHost;
    private string _statusMessage = string.Empty;

    public KnownHostManagerViewModel(IKnownHostStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public ObservableCollection<KnownHostListItemViewModel> VisibleHosts { get; } = new();

    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value ?? string.Empty))
            {
                ApplyFilter();
            }
        }
    }

    public KnownHostListItemViewModel? SelectedHost
    {
        get => _selectedHost;
        set => SetProperty(ref _selectedHost, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasResults => VisibleHosts.Count > 0;

    public bool IsEmpty => !HasResults;

    public string ResultSummary => Query.Length == 0
        ? $"{VisibleHosts.Count} 条受信任记录"
        : $"找到 {VisibleHosts.Count} 条记录";

    public string EmptyMessage => Query.Length == 0
        ? "还没有受信任的主机密钥"
        : "没有匹配的主机密钥";

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;
        try
        {
            await ReloadCoreAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _allHosts.Clear();
            ApplyFilter();
            ErrorMessage = $"无法读取已知主机：{exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> DeleteAsync(
        KnownHostListItemViewModel item,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (IsBusy)
        {
            return false;
        }

        IsBusy = true;
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        try
        {
            var deleted = await _store.DeleteAsync(
                item.Host,
                item.Port,
                item.KeyAlgorithm,
                cancellationToken);
            await ReloadCoreAsync(cancellationToken);
            StatusMessage = deleted
                ? $"已删除 {item.Endpoint} 的 {item.KeyAlgorithm} 密钥。"
                : "该主机密钥已不存在，列表已刷新。";
            return deleted;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            ErrorMessage = $"无法删除已知主机：{exception.Message}";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void ReportFingerprintCopied(KnownHostListItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ErrorMessage = string.Empty;
        StatusMessage = $"已复制 {item.Endpoint} 的 SHA256 指纹。";
    }

    public void ReportClipboardUnavailable()
    {
        StatusMessage = string.Empty;
        ErrorMessage = "当前平台无法访问剪贴板。";
    }

    private async Task ReloadCoreAsync(CancellationToken cancellationToken)
    {
        var records = await _store.GetAllAsync(cancellationToken);
        _allHosts.Clear();
        _allHosts.AddRange(records
            .Select(KnownHostListItemViewModel.FromRecord)
            .OrderBy(item => item.Host, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Port)
            .ThenBy(item => item.KeyAlgorithm, StringComparer.OrdinalIgnoreCase));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = Query.Trim();
        var previousSelection = SelectedHost;
        VisibleHosts.Clear();
        foreach (var item in _allHosts.Where(item => Matches(item, query)))
        {
            VisibleHosts.Add(item);
        }

        SelectedHost = previousSelection is not null && VisibleHosts.Contains(previousSelection)
            ? previousSelection
            : VisibleHosts.FirstOrDefault();
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ResultSummary));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private static bool Matches(KnownHostListItemViewModel item, string query) =>
        query.Length == 0
        || item.Endpoint.Contains(query, StringComparison.OrdinalIgnoreCase)
        || item.Host.Contains(query, StringComparison.OrdinalIgnoreCase)
        || item.KeyAlgorithm.Contains(query, StringComparison.OrdinalIgnoreCase)
        || item.FingerprintSha256.Contains(query, StringComparison.OrdinalIgnoreCase);
}
