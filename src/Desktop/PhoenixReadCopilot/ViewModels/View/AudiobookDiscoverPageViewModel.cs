using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 听书发现页视图模型.
/// </summary>
internal sealed partial class AudiobookDiscoverPageViewModel(
    IDiscoverService discoverService,
    ILogger<AudiobookDiscoverPageViewModel> logger,
    DispatcherQueue dispatcherQueue
) : ViewModelBase
{
    private readonly IDiscoverService _discoverService = discoverService;
    private readonly ILogger<AudiobookDiscoverPageViewModel> _logger = logger;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly HashSet<string> _seenIds = [with(StringComparer.Ordinal)];

    private string? _cursor;
    private bool _hasMore = true;
    private bool _hasInitialized;
    private long _currentRequestId;
    private CancellationTokenSource? _loadCts;

    /// <summary>
    /// 是否正在加载听书内容.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentEmpty))]
    public partial bool IsLoading { get; set; }

    /// <summary>
    /// 是否还有更多内容可加载.
    /// </summary>
    public bool HasMore => _hasMore;

    /// <summary>
    /// 列表是否为空且不在加载中.
    /// </summary>
    public bool IsCurrentEmpty => !IsLoading && Audiobooks.Count == 0;

    /// <summary>
    /// 列表内容已更新事件.
    /// </summary>
    public event EventHandler? DataUpdated;

    /// <summary>
    /// 列表已重置（需要滚动回顶部）.
    /// </summary>
    public event EventHandler? ListReset;

    /// <summary>
    /// 有声听书集合.
    /// </summary>
    public ObservableCollection<AudiobookDiscoverItemViewModel> Audiobooks { get; } = [];

    /// <summary>
    /// 初始化加载首屏数据.
    /// </summary>
    public Task InitializeAsync()
    {
        if (_hasInitialized)
        {
            return Task.CompletedTask;
        }

        _hasInitialized = true;
        return LoadMoreAsync();
    }

    [RelayCommand]
    private Task RefreshAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
        ++_currentRequestId;
        IsLoading = false;

        Audiobooks.Clear();
        _seenIds.Clear();
        _cursor = null;
        _hasMore = true;
        _hasInitialized = true;
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(IsCurrentEmpty));
        ListReset?.Invoke(this, EventArgs.Empty);

        return LoadMoreAsync();
    }

    /// <summary>
    /// 触底拉取下一页有声听书.
    /// </summary>
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !_hasMore)
        {
            return;
        }

        IsLoading = true;
        long requestId = ++_currentRequestId;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _loadCts.Token;

        try
        {
            string? requestCursor = _cursor;
            DiscoverPage<Audiobook> page = await _discoverService.GetAudiobookDiscoverPageAsync(
                cursor: requestCursor,
                cancellationToken: ct
            );

            if (requestId != _currentRequestId || ct.IsCancellationRequested)
            {
                return;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                int addedCount = 0;
                foreach (Audiobook audiobook in page.Items)
                {
                    if (!string.IsNullOrWhiteSpace(audiobook.Id) && _seenIds.Add(audiobook.Id))
                    {
                        Audiobooks.Add(new AudiobookDiscoverItemViewModel(audiobook));
                        addedCount++;
                    }
                }

                bool hasValidCursor =
                    !string.IsNullOrWhiteSpace(page.Cursor)
                    && !string.Equals(page.Cursor, requestCursor, StringComparison.Ordinal);
                _cursor = hasValidCursor ? page.Cursor : _cursor;
                _hasMore = page.HasMore && hasValidCursor;
                OnPropertyChanged(nameof(HasMore));
                OnPropertyChanged(nameof(IsCurrentEmpty));

                if (addedCount > 0)
                {
                    DataUpdated?.Invoke(this, EventArgs.Empty);
                }
            });
        }
        catch (OperationCanceledException)
        {
            // 请求已取消，正常忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载听书发现页内容失败.");
        }
        finally
        {
            if (requestId == _currentRequestId)
            {
                _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
                {
                    if (requestId == _currentRequestId)
                    {
                        IsLoading = false;
                        OnPropertyChanged(nameof(IsCurrentEmpty));
                    }
                });
            }
        }
    }
}
