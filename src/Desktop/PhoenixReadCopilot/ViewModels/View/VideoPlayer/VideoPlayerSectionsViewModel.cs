using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Components;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 播放器侧边栏分区视图模型（信息、分集、短剧评价、评论、相关推荐）.
/// </summary>
internal sealed partial class VideoPlayerSectionsViewModel(
    VideoPlayerMetadataViewModel metadata,
    VideoPlayerPlaylistViewModel playlist,
    CommentMainViewModel comments,
    DramaReviewSectionDetailViewModel dramaReviews,
    IDramaService dramaService,
    ISettingsService settingsService,
    ILogger<VideoPlayerSectionsViewModel> logger
) : ViewModelBase
{
    private readonly VideoPlayerMetadataViewModel _metadata = metadata;
    private readonly VideoPlayerPlaylistViewModel _playlist = playlist;
    private readonly CommentMainViewModel _comments = comments;
    private readonly DramaReviewSectionDetailViewModel _dramaReviews = dramaReviews;
    private readonly IDramaService _dramaService = dramaService;
    private readonly ISettingsService _settingsService = settingsService;
    private readonly ILogger<VideoPlayerSectionsViewModel> _logger = logger;

    private VideoPlayerRelatedWorksSectionViewModel? _relatedWorksSection;
    private VideoPlayerGuessYouLikeSectionViewModel? _guessYouLikeSection;
    private bool _hasManualSectionSelection;

    /// <summary>
    /// 分区列表已初始化.
    /// </summary>
    public event EventHandler? SectionInitialized;

    [ObservableProperty]
    public partial IPlayerSectionDetailViewModel? SelectedSection { get; set; }

    [ObservableProperty]
    public partial List<IPlayerSectionDetailViewModel>? Sections { get; set; }

    /// <summary>
    /// 初始化基础分区列表.
    /// </summary>
    public void InitializeBaseSections(
        VideoPlayerInfoSectionDetailViewModel infoSection,
        string? initialEpisodeId
    )
    {
        _hasManualSectionSelection = false;
        List<IPlayerSectionDetailViewModel> sections = [infoSection];

        if (_metadata.IsLocalMode)
        {
            Sections = sections;
            SelectSectionInternal(ResolveInitialSection(sections), isUserAction: false);
            SectionInitialized?.Invoke(this, EventArgs.Empty);
            return;
        }

        string mediaId = _metadata.DramaId;
        if (_metadata.CurrentMediaType == MediaType.Drama)
        {
            _dramaReviews.Initialize(mediaId);
            if (!string.IsNullOrEmpty(initialEpisodeId))
            {
                _comments.Initialize(
                    CommentTarget.FromEpisode(mediaId, initialEpisodeId),
                    SortOrder.Hot,
                    Strings.Resources.EpisodeComments
                );
            }
            else
            {
                _comments.SetTitle(Strings.Resources.EpisodeComments);
            }

            _relatedWorksSection = new VideoPlayerRelatedWorksSectionViewModel(
                _dramaService,
                _logger
            );
            _relatedWorksSection.Initialize(mediaId);

            _guessYouLikeSection = new VideoPlayerGuessYouLikeSectionViewModel(
                _dramaService,
                _logger
            );
            _guessYouLikeSection.Initialize(mediaId);

            sections.Add(_dramaReviews);
            sections.Add(_comments);
            sections.Add(_relatedWorksSection);
            sections.Add(_guessYouLikeSection);
        }
        else if (_metadata.CurrentMediaType == MediaType.VideoAlbum)
        {
            if (!string.IsNullOrEmpty(initialEpisodeId))
            {
                _comments.Initialize(
                    CommentTarget.FromShortVideo(initialEpisodeId),
                    SortOrder.Hot,
                    Strings.Resources.EpisodeComments
                );
            }
            else
            {
                _comments.SetTitle(Strings.Resources.EpisodeComments);
            }

            sections.Add(_comments);
        }
        else
        {
            string vid = !string.IsNullOrEmpty(initialEpisodeId) ? initialEpisodeId : mediaId;
            _comments.Initialize(
                CommentTarget.FromShortVideo(vid),
                SortOrder.Hot,
                Strings.Resources.Comments
            );
            sections.Add(_comments);
        }

        Sections = sections;
        SelectSectionInternal(ResolveInitialSection(sections), isUserAction: false);
        _playlist.UpdateNextVideoState();
        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 在后台预加载相关推荐与猜你喜欢分区.
    /// </summary>
    public void StartBackgroundRecommendations(CancellationToken pageToken)
    {
        _relatedWorksSection?.StartBackgroundLoad(pageToken);
        _guessYouLikeSection?.StartBackgroundLoad(pageToken);
    }

    /// <summary>
    /// 初始化短剧评价分区.
    /// </summary>
    public void InitializeDramaReviews(string dramaId) => _dramaReviews.Initialize(dramaId);

    /// <summary>
    /// 初始化或切换评论区目标.
    /// </summary>
    public void UpdateComments(CommentTarget target, string title, bool loadIfSelected = false)
    {
        _comments.Initialize(target, SortOrder.Hot, title);
        if (loadIfSelected && SelectedSection == _comments)
        {
            _ = _comments.TryFirstLoadAsync();
        }
    }

    /// <summary>
    /// 更新评论总数展示.
    /// </summary>
    public void UpdateCommentCount(long count) => _comments.SetCommentCount(count);

    /// <summary>
    /// 如有需要则插入分集列表分区.
    /// </summary>
    public void InsertPartSectionIfNeeded(Action<PlayerPartItem> onPartSelected)
    {
        IReadOnlyList<PlayerPartItem>? parts = _playlist.Parts;
        if (Sections is null || parts is null)
        {
            return;
        }

        if (_metadata.CurrentMediaType == MediaType.ShortVideo)
        {
            if (
                _metadata.IsLocalMode
                || parts.Count <= 1
                || Sections.OfType<VideoPlayerPlaylistSectionViewModel>().Any()
            )
            {
                return;
            }

            VideoPlayerPlaylistSectionViewModel playlistSection = new(
                parts,
                _playlist.CurrentPart?.VideoId ?? string.Empty,
                onPartSelected
            );
            Sections.Insert(1, playlistSection);
            SectionInitialized?.Invoke(this, EventArgs.Empty);
            return;
        }

        bool hasParts = _metadata.IsLocalMode
            ? (_metadata.CurrentMediaType is MediaType.Drama or MediaType.VideoAlbum)
                && parts.Count > 0
            : parts.Count > 1;

        if (!hasParts || Sections.OfType<VideoPlayerPartSectionDetailViewModel>().Any())
        {
            return;
        }

        VideoPlayerPartSectionDetailViewModel partSection = new(
            parts,
            _playlist.CurrentPart?.VideoId ?? string.Empty,
            onPartSelected,
            _settingsService
        );
        Sections.Insert(1, partSection);
        if (
            !_hasManualSectionSelection
            && string.Equals(
                _settingsService.Settings.VideoPlayerPageLastSelectedSectionId,
                nameof(VideoPlayerPartSectionDetailViewModel),
                StringComparison.Ordinal
            )
        )
        {
            SelectSectionInternal(partSection, isUserAction: false);
        }

        SectionInitialized?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 同步更新分集分区中的当前选中项.
    /// </summary>
    public void UpdateSelectedPartInSection(PlayerPartItem part)
    {
        VideoPlayerPartSectionDetailViewModel? partSection = Sections
            ?.OfType<VideoPlayerPartSectionDetailViewModel>()
            .FirstOrDefault();
        partSection?.UpdateSelectedPart(part);

        VideoPlayerPlaylistSectionViewModel? playlistSection = Sections
            ?.OfType<VideoPlayerPlaylistSectionViewModel>()
            .FirstOrDefault();
        playlistSection?.UpdateSelectedPart(part);
    }

    /// <summary>
    /// 用户主动切换侧边栏分区.
    /// </summary>
    public void SelectSection(IPlayerSectionDetailViewModel section) =>
        SelectSectionInternal(section, isUserAction: true);

    /// <summary>
    /// 重置分区状态.
    /// </summary>
    public void Reset()
    {
        _relatedWorksSection = null;
        _guessYouLikeSection = null;
        SelectedSection = null;
        Sections?.Clear();
        Sections = null;
    }

    private void SelectSectionInternal(IPlayerSectionDetailViewModel? section, bool isUserAction)
    {
        if (section is null || section == SelectedSection)
        {
            return;
        }

        SelectedSection = section;
        if (isUserAction)
        {
            _hasManualSectionSelection = true;
            _settingsService.Settings.VideoPlayerPageLastSelectedSectionId = section.GetType().Name;
        }

        _ = SelectedSection.TryFirstLoadAsync();
    }

    private IPlayerSectionDetailViewModel ResolveInitialSection(
        IReadOnlyList<IPlayerSectionDetailViewModel> sections
    )
    {
        string? lastSelectedId = _settingsService.Settings.VideoPlayerPageLastSelectedSectionId;
        if (!string.IsNullOrEmpty(lastSelectedId))
        {
            IPlayerSectionDetailViewModel? matched = sections.FirstOrDefault(s =>
                string.Equals(s.GetType().Name, lastSelectedId, StringComparison.Ordinal)
            );
            if (matched is not null)
            {
                return matched;
            }
        }

        return sections[0];
    }
}
