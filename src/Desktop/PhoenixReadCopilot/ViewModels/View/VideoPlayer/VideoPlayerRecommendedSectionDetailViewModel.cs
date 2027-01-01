using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器侧栏推荐条目（带跨类型去重键）.
/// </summary>
internal readonly record struct PlayerRecommendedEntry(string Key, object Item);

/// <summary>
/// 播放器侧栏推荐列表基类（供"关联作品"与"猜你喜欢"共同复用，支持混排）.
/// </summary>
internal abstract partial class VideoPlayerRecommendedSectionViewModelBase(
    IContentService contentService,
    ILogger logger
) : ViewModelBase, IPlayerSectionDetailViewModel
{
    protected readonly IContentService ContentService = contentService;
    protected readonly ILogger Logger = logger;

    private readonly HashSet<string> _seenKeys = [with(StringComparer.OrdinalIgnoreCase)];
    private string _dramaId = string.Empty;
    private Task? _loadingTask;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    public partial ObservableCollection<object> Items { get; set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    protected string DramaId => _dramaId;
    public virtual bool HasMore => false;

    /// <inheritdoc/>
    public abstract string Title { get; }

    /// <summary>
    /// 初始化区块并重置旧数据.
    /// </summary>
    public void Initialize(string dramaId)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
        _loadingTask = null;
        _dramaId = dramaId;
        IsLoading = false;
        IsEmpty = false;
        ResetPagination();
        _seenKeys.Clear();
        Items.Clear();
    }

    protected virtual void ResetPagination() { }

    /// <summary>
    /// 在清空重建列表前供子类插入置顶条目.
    /// </summary>
    protected virtual void AddPinnedEntries(HashSet<string> seenKeys, Collection<object> items) { }

    protected bool TryInsertPinnedItem(string key, object item)
    {
        if (!_seenKeys.Add(key))
        {
            return false;
        }

        Items.Insert(0, item);
        IsEmpty = Items.Count == 0;
        return true;
    }

    /// <summary>
    /// 在后台启动初始加载（不阻塞首屏）.
    /// </summary>
    public void StartBackgroundLoad(CancellationToken externalToken = default)
    {
        if (string.IsNullOrEmpty(_dramaId) || Items.Count > 0 || _loadingTask is not null)
        {
            return;
        }

        _loadCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        _loadingTask = LoadPageAsync(_dramaId, clearExisting: true, _loadCts.Token);
    }

    public async Task TryFirstLoadAsync()
    {
        if (Items.Count > 0 || string.IsNullOrEmpty(_dramaId))
        {
            return;
        }

        if (_loadingTask is not null)
        {
            await _loadingTask;
            return;
        }

        StartBackgroundLoad();
        if (_loadingTask is not null)
        {
            await _loadingTask;
        }
    }

    /// <summary>
    /// 分页加载更多（若子类支持分页）.
    /// </summary>
    public async Task LoadMoreAsync()
    {
        if (IsLoading || !HasMore || string.IsNullOrEmpty(_dramaId))
        {
            return;
        }

        using CancellationTokenSource cts = new();
        await LoadPageAsync(_dramaId, clearExisting: false, cts.Token);
    }

    protected abstract Task<IReadOnlyList<PlayerRecommendedEntry>> FetchItemsAsync(
        string dramaId,
        CancellationToken cancellationToken
    );

    private async Task LoadPageAsync(
        string dramaId,
        bool clearExisting,
        CancellationToken cancellationToken
    )
    {
        IsLoading = true;
        try
        {
            IReadOnlyList<PlayerRecommendedEntry> entries = await FetchItemsAsync(
                dramaId,
                cancellationToken
            );
            if (cancellationToken.IsCancellationRequested || dramaId != _dramaId)
            {
                return;
            }

            if (clearExisting)
            {
                _seenKeys.Clear();
                Items.Clear();
                AddPinnedEntries(_seenKeys, Items);
            }

            foreach (PlayerRecommendedEntry entry in entries)
            {
                if (_seenKeys.Add(entry.Key))
                {
                    Items.Add(entry.Item);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Logger.ZLogError(ex, $"加载推荐列表失败 ({Title}).");
        }
        finally
        {
            if (dramaId == _dramaId)
            {
                IsLoading = false;
                IsEmpty = Items.Count == 0;
            }
        }
    }
}

/// <summary>
/// 短剧侧栏：关联作品（原著小说置顶 + 相关推荐短剧混排）.
/// </summary>
internal sealed partial class VideoPlayerRelatedWorksSectionViewModel(
    IContentService contentService,
    ILogger logger
) : VideoPlayerRecommendedSectionViewModelBase(contentService, logger)
{
    private Novel? _sourceNovel;

    public override string Title => Resources.RelatedWorks;

    /// <summary>
    /// 设置原著小说并置顶展示（若存在且属于当前短剧）.
    /// </summary>
    public void SetSourceNovel(string dramaId, Novel? novel)
    {
        if (dramaId != DramaId || novel is null || string.IsNullOrEmpty(novel.Id))
        {
            return;
        }

        _sourceNovel = novel;
        TryInsertPinnedItem("n:" + novel.Id, new PlayerRecommendedNovelItemViewModel(novel));
    }

    protected override void ResetPagination() => _sourceNovel = null;

    protected override void AddPinnedEntries(HashSet<string> seenKeys, Collection<object> items)
    {
        if (_sourceNovel is { Id.Length: > 0 } novel && seenKeys.Add("n:" + novel.Id))
        {
            items.Add(new PlayerRecommendedNovelItemViewModel(novel));
        }
    }

    protected override async Task<IReadOnlyList<PlayerRecommendedEntry>> FetchItemsAsync(
        string dramaId,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<Drama> dramas = await ContentService.GetDramaRelatedDramasAsync(
            dramaId,
            cancellationToken
        );
        List<PlayerRecommendedEntry> entries = new(dramas.Count);
        foreach (Drama drama in dramas)
        {
            if (!string.IsNullOrEmpty(drama.Id))
            {
                entries.Add(
                    new(
                        "d:" + drama.Id,
                        new DramaItemViewModel(drama, VideoCardStyle.PlayerRecommended)
                    )
                );
            }
        }

        return entries;
    }
}

/// <summary>
/// 短剧侧栏：猜你喜欢（支持短剧与图文帖子混排及滚动分页）.
/// </summary>
internal sealed partial class VideoPlayerGuessYouLikeSectionViewModel(
    IContentService contentService,
    ILogger logger
) : VideoPlayerRecommendedSectionViewModelBase(contentService, logger)
{
    private int _offset;
    private string _cellId = string.Empty;
    private string _sessionId = string.Empty;
    private bool _hasMore = true;

    public override string Title => Resources.GuessYouLike;
    public override bool HasMore => _hasMore;

    protected override void ResetPagination()
    {
        _offset = 0;
        _cellId = string.Empty;
        _sessionId = string.Empty;
        _hasMore = true;
    }

    protected override async Task<IReadOnlyList<PlayerRecommendedEntry>> FetchItemsAsync(
        string dramaId,
        CancellationToken cancellationToken
    )
    {
        RecommendationFeedPage page = await ContentService.GetDramaGuessYouLikeAsync(
            dramaId,
            offset: _offset,
            cellId: _cellId,
            sessionId: _sessionId,
            cancellationToken: cancellationToken
        );
        _offset = page.NextOffset;
        _cellId = page.CellId;
        _sessionId = page.SessionId;
        _hasMore = page.HasMore;

        List<PlayerRecommendedEntry> entries = new(page.Items.Count);
        foreach (RecommendationFeedItem item in page.Items)
        {
            switch (item.Value)
            {
                case Drama drama when !string.IsNullOrEmpty(drama.Id):
                    entries.Add(
                        new(
                            "d:" + drama.Id,
                            new DramaItemViewModel(drama, VideoCardStyle.PlayerRecommended)
                        )
                    );
                    break;
                case Post post when !string.IsNullOrEmpty(post.Id):
                    entries.Add(new("p:" + post.Id, new PlayerRecommendedPostItemViewModel(post)));
                    break;
            }
        }

        return entries;
    }
}
