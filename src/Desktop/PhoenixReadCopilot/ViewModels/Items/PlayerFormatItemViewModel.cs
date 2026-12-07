using PhoenixReadApi;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Player;
using PhoenixReadCopilot.Strings;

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
            MediaDefinition.P1080 => Resources.Quality1080P,
            MediaDefinition.P720 => Resources.Quality720P,
            MediaDefinition.P540 => Resources.Quality540P,
            MediaDefinition.P480 => Resources.Quality480P,
            MediaDefinition.P360 => Resources.Quality360P,
            _ => !string.IsNullOrWhiteSpace(media.QualityName)
            && !media.QualityName.Equals("normal", StringComparison.OrdinalIgnoreCase)
                ? media.QualityName
                : Resources.Unknown,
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
