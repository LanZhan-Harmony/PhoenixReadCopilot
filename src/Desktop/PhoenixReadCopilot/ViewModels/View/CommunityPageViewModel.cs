using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 社区发现页视图模型（单游标同时填充图文与短视频两个集合）.
/// </summary>
internal sealed partial class CommunityPageViewModel : ViewModelBase
{
    private const int MinBatchThreshold = 6;
    private const int MaxSafetyPages = 6;

    private readonly IDiscoverService _discoverService;
    private readonly ILogger<CommunityPageViewModel> _logger;
    private readonly DispatcherQueue _dispatcherQueue;

    private readonly CommunitySectionItemViewModel _postSection;
    private readonly CommunitySectionItemViewModel _shortVideoSection;
    private readonly HashSet<string> _seenPostIds = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _seenShortVideoIds = [with(StringComparer.Ordinal)];

    private string? _cursor;
    private bool _hasMore = true;
    private bool _hasInitialized;
    private long _currentRequestId;
    private CancellationTokenSource? _loadCts;

    /// <summary>
    /// 是否正在加载社区内容.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentEmpty))]
    public partial bool IsLoading { get; set; }

    /// <summary>
    /// 当前选中的社区分区.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCurrentEmpty))]
    public partial CommunitySectionItemViewModel? SelectedSection { get; set; }

    /// <summary>
    /// 是否还有更多内容可加载.
    /// </summary>
    public bool HasMore => _hasMore;

    /// <summary>
    /// 当前分区是否为空且不在加载中.
    /// </summary>
    public bool IsCurrentEmpty => !IsLoading && CurrentCollectionCount == 0;

    /// <summary>
    /// 社区内容列表已更新事件.
    /// </summary>
    public event EventHandler? DataUpdated;

    /// <summary>
    /// 图文帖子集合.
    /// </summary>
    public ObservableCollection<CommunityPostItemViewModel> Posts { get; } = [];

    /// <summary>
    /// 独立短视频集合.
    /// </summary>
    public ObservableCollection<CommunityShortVideoItemViewModel> ShortVideos { get; } = [];

    private int CurrentCollectionCount =>
        SelectedSection?.SectionType == CommunitySectionType.ShortVideo
            ? ShortVideos.Count
            : Posts.Count;

    public CommunityPageViewModel(
        IDiscoverService discoverService,
        ILogger<CommunityPageViewModel> logger,
        DispatcherQueue dispatcherQueue
    )
    {
        _discoverService = discoverService;
        _logger = logger;
        _dispatcherQueue = dispatcherQueue;

        _postSection = new CommunitySectionItemViewModel(
            CommunitySectionType.Post,
            Resources.Post,
            this
        );
        _shortVideoSection = new CommunitySectionItemViewModel(
            CommunitySectionType.ShortVideo,
            Resources.ShortVideo,
            this
        );
        SelectedSection = _postSection;
    }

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

    /// <summary>
    /// 切换图文 / 短视频分区.
    /// </summary>
    public Task SelectSectionAsync(CommunitySectionType sectionType)
    {
        if (SelectedSection?.SectionType == sectionType)
        {
            return Task.CompletedTask;
        }

        SelectedSection =
            sectionType == CommunitySectionType.ShortVideo ? _shortVideoSection : _postSection;

        if (CurrentCollectionCount == 0 && _hasMore && !IsLoading)
        {
            return LoadMoreAsync();
        }

        DataUpdated?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task RefreshAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
        ++_currentRequestId;
        IsLoading = false;

        Posts.Clear();
        ShortVideos.Clear();
        _seenPostIds.Clear();
        _seenShortVideoIds.Clear();
        _cursor = null;
        _hasMore = true;
        _hasInitialized = true;
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(IsCurrentEmpty));

        return LoadMoreAsync();
    }

    /// <summary>
    /// 拉取下一页社区发现流并同时填充图文与短视频两个集合.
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
            int addedForActiveTab = 0;
            int totalAdded = 0;
            int safetyPages = 0;

            while (_hasMore && safetyPages < MaxSafetyPages && !ct.IsCancellationRequested)
            {
                safetyPages++;
                string? requestCursor = _cursor;
                DiscoverPage<CommunityDiscoverItem> page =
                    await _discoverService.GetCommunityDiscoverPageAsync(
                        cursor: requestCursor,
                        cancellationToken: ct
                    );

                if (requestId != _currentRequestId || ct.IsCancellationRequested)
                {
                    return;
                }

                TaskCompletionSource<(int AddedPosts, int AddedVideos)> tcs = new();
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (requestId != _currentRequestId || ct.IsCancellationRequested)
                    {
                        tcs.TrySetResult((0, 0));
                        return;
                    }

                    (int postsAdded, int videosAdded) = AppendPage(page);
                    tcs.TrySetResult((postsAdded, videosAdded));
                });

                (int addedPosts, int addedVideos) = await tcs.Task;
                totalAdded += addedPosts + addedVideos;
                addedForActiveTab +=
                    SelectedSection?.SectionType == CommunitySectionType.ShortVideo
                        ? addedVideos
                        : addedPosts;

                if (addedForActiveTab >= MinBatchThreshold || !_hasMore)
                {
                    break;
                }
            }

            if (totalAdded > 0 && requestId == _currentRequestId && !ct.IsCancellationRequested)
            {
                _dispatcherQueue.TryEnqueue(() =>
                {
                    if (requestId == _currentRequestId && !ct.IsCancellationRequested)
                    {
                        DataUpdated?.Invoke(this, EventArgs.Empty);
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // 请求已取消，正常忽略
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"加载社区发现页内容失败.");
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
                        OnPropertyChanged(nameof(HasMore));
                        OnPropertyChanged(nameof(IsCurrentEmpty));
                    }
                });
            }
        }
    }

    private (int AddedPosts, int AddedVideos) AppendPage(DiscoverPage<CommunityDiscoverItem> page)
    {
        int addedPosts = 0;
        int addedVideos = 0;

        foreach (CommunityDiscoverItem item in page.Items)
        {
            switch (item.Value)
            {
                case Post post
                    when !string.IsNullOrWhiteSpace(post.Id) && _seenPostIds.Add(post.Id):
                    Posts.Add(new CommunityPostItemViewModel(post));
                    addedPosts++;
                    break;
                case ShortVideo sv
                    when !string.IsNullOrWhiteSpace(sv.Id) && _seenShortVideoIds.Add(sv.Id):
                    ShortVideos.Add(
                        new CommunityShortVideoItemViewModel(
                            sv,
                            getPlaylistVideos: BuildShortVideoPlaylist
                        )
                    );
                    addedVideos++;
                    break;
            }
        }

        string nextCursor = page.Cursor;
        bool hasValidCursor =
            !string.IsNullOrWhiteSpace(nextCursor)
            && !string.Equals(nextCursor, _cursor, StringComparison.Ordinal);

        _cursor = hasValidCursor ? nextCursor : _cursor;
        _hasMore = page.HasMore && hasValidCursor;
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(IsCurrentEmpty));

        return (addedPosts, addedVideos);
    }

    private IReadOnlyList<ShortVideo> BuildShortVideoPlaylist(
        CommunityShortVideoItemViewModel current
    )
    {
        int index = ShortVideos.IndexOf(current);
        if (index < 0)
        {
            return [current.Data];
        }

        List<ShortVideo> playlist = [current.Data];
        for (int i = index + 1; i < ShortVideos.Count; i++)
        {
            playlist.Add(ShortVideos[i].Data);
        }

        return playlist;
    }
}
