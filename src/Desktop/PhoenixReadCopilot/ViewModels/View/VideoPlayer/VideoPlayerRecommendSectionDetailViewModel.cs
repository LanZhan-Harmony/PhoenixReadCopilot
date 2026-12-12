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
/// 播放器侧栏推荐短剧列表基类（供"关联作品"与"猜你喜欢"共同复用）.
/// </summary>
internal abstract partial class VideoPlayerRecommendSectionViewModelBase(
    IContentService contentService,
    ILogger logger
) : ViewModelBase, IPlayerSectionDetailViewModel
{
    protected readonly IContentService ContentService = contentService;
    protected readonly ILogger Logger = logger;

    private string _dramaId = string.Empty;
    private Task? _loadingTask;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    public partial ObservableCollection<DramaItemViewModel> Items { get; set; } = [];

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
        Items.Clear();
    }

    protected virtual void ResetPagination() { }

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

    protected abstract Task<IReadOnlyList<Drama>> FetchDramasAsync(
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
            IReadOnlyList<Drama> dramas = await FetchDramasAsync(dramaId, cancellationToken);
            if (cancellationToken.IsCancellationRequested || dramaId != _dramaId)
            {
                return;
            }

            if (clearExisting)
            {
                Items.Clear();
            }

            HashSet<string> existingIds = [with(StringComparer.OrdinalIgnoreCase)];
            foreach (DramaItemViewModel existing in Items)
            {
                existingIds.Add(existing.Drama.Id);
            }

            foreach (Drama drama in dramas)
            {
                if (existingIds.Add(drama.Id))
                {
                    Items.Add(new DramaItemViewModel(drama, VideoCardStyle.PlayerRecommend));
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Logger.ZLogError(ex, $"加载推荐短剧列表失败 ({Title}).");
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
/// 短剧侧栏：关联作品（仅筛选 Drama）.
/// </summary>
internal sealed partial class VideoPlayerRelatedWorksSectionViewModel(
    IContentService contentService,
    ILogger logger
) : VideoPlayerRecommendSectionViewModelBase(contentService, logger)
{
    public override string Title => Resources.RelatedWorks;

    protected override async Task<IReadOnlyList<Drama>> FetchDramasAsync(
        string dramaId,
        CancellationToken cancellationToken
    )
    {
        IReadOnlyList<RelatedWorkItem> works = await ContentService.GetDramaRelatedWorksAsync(
            dramaId,
            cancellationToken
        );
        return [.. works.Select(w => w.Value).OfType<Drama>()];
    }
}

/// <summary>
/// 短剧侧栏：猜你喜欢（仅筛选 Drama，支持滚动分页）.
/// </summary>
internal sealed partial class VideoPlayerGuessYouLikeSectionViewModel(
    IContentService contentService,
    ILogger logger
) : VideoPlayerRecommendSectionViewModelBase(contentService, logger)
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

    protected override async Task<IReadOnlyList<Drama>> FetchDramasAsync(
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
        return [.. page.Items.Select(item => item.Value).OfType<Drama>()];
    }
}
