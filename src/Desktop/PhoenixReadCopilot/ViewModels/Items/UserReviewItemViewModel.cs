using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Pages.Overlay;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 用户空间短剧剧评条目模型.
/// </summary>
internal sealed partial class UserReviewItemViewModel(UserReview review) : ViewModelBase
{
    /// <summary>
    /// 原始数据实体.
    /// </summary>
    public UserReview Data { get; } = review;

    /// <summary>
    /// 剧评 ID.
    /// </summary>
    public string Id => Data.Id;

    /// <summary>
    /// 短剧 ID.
    /// </summary>
    public string DramaId => Data.Drama.Id;

    /// <summary>
    /// 短剧标题.
    /// </summary>
    public string DramaTitle => Data.Drama.Title;

    /// <summary>
    /// 短剧封面 Uri.
    /// </summary>
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(review.Drama.CoverUrl);

    /// <summary>
    /// 剧评内容.
    /// </summary>
    public string Content => Data.Content;

    /// <summary>
    /// 评分（10分制）.
    /// </summary>
    public int Rating => Data.Rating;

    /// <summary>
    /// 评分后缀文案（如“观看2小时后点评”）.
    /// </summary>
    public string RatingText => Data.RatingText;

    /// <summary>
    /// 获赞数量.
    /// </summary>
    public long LikeCount => Data.LikeCount;

    /// <summary>
    /// 回复总数.
    /// </summary>
    public long ReplyCount => Data.ReplyCount;

    /// <summary>
    /// 配图列表.
    /// </summary>
    public IReadOnlyList<CommentImage> Images => Data.Images;

    /// <summary>
    /// 是否有配图.
    /// </summary>
    public bool HasImages => Data.Images.Count > 0;

    /// <summary>
    /// 格式化时间.
    /// </summary>
    public string PublishTime
    {
        get
        {
            if (Data.CreatedAtUnixSeconds <= 0)
            {
                return string.Empty;
            }

            DateTimeOffset time = DateTimeOffset
                .FromUnixTimeSeconds(Data.CreatedAtUnixSeconds)
                .ToLocalTime();
            return time.ToString("yyyy-MM-dd HH:mm");
        }
    }

    [RelayCommand]
    private void PlayDrama()
    {
        if (!string.IsNullOrEmpty(DramaId))
        {
            PlayableMedia playable = new(
                DramaId,
                DramaTitle,
                CoverUri,
                Drama: Data.Drama
            );
            ItemServices.Navigation.NavigateToOver(typeof(VideoPlayerPage), playable);
        }
    }
}
