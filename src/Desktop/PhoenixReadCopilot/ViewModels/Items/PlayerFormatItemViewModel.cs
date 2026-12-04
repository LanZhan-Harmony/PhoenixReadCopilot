using PhoenixReadApi;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Player;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 播放器画质项视图模型.
/// </summary>
internal sealed partial class PlayerFormatItemViewModel : ViewModelBase
{
    /// <summary>
    /// 格式数据实体.
    /// </summary>
    public PlayerFormatInformation Data { get; }

    /// <summary>
    /// 红果媒体源对象.
    /// </summary>
    public PlaybackMedia? PlaybackMedia { get; set; }

    public PlayerFormatItemViewModel(PlayerFormatInformation data)
    {
        Data = data;
    }

    /// <summary>
    /// 使用红果 PlaybackMedia 初始化画质项.
    /// </summary>
    public PlayerFormatItemViewModel(PlaybackMedia media)
    {
        Data = new PlayerFormatInformation(GetQualityScore(media), FormatDescription(media));
        PlaybackMedia = media;
    }

    /// <summary>
    /// 获取画质综合得分或分辨率数值用于排序.
    /// </summary>
    public static int GetQualityScore(PlaybackMedia media) =>
        MediaQualityHelper.GetQualityScore(media);

    /// <summary>
    /// 获取用于画质选项去重的分组键.
    /// </summary>
    public static string GetFormatKey(PlaybackMedia media)
    {
        string desc = FormatDescription(media);
        return desc;
    }

    /// <summary>
    /// 生成标准易懂的清晰度文案.
    /// </summary>
    public static string FormatDescription(PlaybackMedia media)
    {
        return media.Definition switch
        {
            MediaDefinition.P1080 => "1080P 超清",
            MediaDefinition.P720 => "720P 高清",
            MediaDefinition.P540 => "540P 准高清",
            MediaDefinition.P480 => "480P 标清",
            MediaDefinition.P360 => "360P 流畅",
            _ => !string.IsNullOrWhiteSpace(media.QualityName)
            && !media.QualityName.Equals("normal", StringComparison.OrdinalIgnoreCase)
                ? media.QualityName
                : "未知",
        };
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        if (obj is PlayerFormatItemViewModel other)
        {
            if (PlaybackMedia is not null && other.PlaybackMedia is not null)
            {
                return PlaybackMedia.Url == other.PlaybackMedia.Url
                    && Data.Quality == other.Data.Quality;
            }

            return Data.Quality == other.Data.Quality;
        }

        return false;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Data.Quality, PlaybackMedia?.Url);
    }
}
