using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Helpers;

/// <summary>
/// 视频清晰度匹配与排序辅助类.
/// </summary>
public static class MediaQualityHelper
{
    /// <summary>
    /// 计算有效短边分辨率（竖屏取宽，横屏取高）.
    /// </summary>
    public static int GetEffectiveResolution(PlaybackMedia media)
    {
        if (media is { Width: > 0, Height: > 0 })
        {
            return Math.Min(media.Width, media.Height);
        }

        if (media.Height > 0)
        {
            return media.Height;
        }

        return media.Definition switch
        {
            MediaDefinition.P1080 => 1080,
            MediaDefinition.P720 => 720,
            MediaDefinition.P540 => 540,
            MediaDefinition.P480 => 480,
            MediaDefinition.P360 => 360,
            _ => 0,
        };
    }

    /// <summary>
    /// 获取清晰度综合评分用于排序.
    /// </summary>
    public static int GetQualityScore(PlaybackMedia media)
    {
        int res = GetEffectiveResolution(media);
        if (res > 0)
        {
            return res;
        }

        if (media.Quality > 0)
        {
            return media.Quality;
        }

        return (int)media.Definition;
    }

    /// <summary>
    /// 按清晰度偏好选择最佳媒体流（优先精确匹配，其次向下就近降级，最后向上就近兜底）.
    /// </summary>
    public static PlaybackMedia? SelectBestMedia(
        IEnumerable<PlaybackMedia>? mediaList,
        VideoQualityPreference preference
    )
    {
        if (mediaList is null)
        {
            return null;
        }

        List<PlaybackMedia> list = [.. mediaList.Where(m => !string.IsNullOrWhiteSpace(m.Url))];
        if (list.Count == 0)
        {
            return null;
        }

        int target = (int)preference;

        // 1. 精确匹配分辨率
        PlaybackMedia? exact = list
            .Where(m => GetEffectiveResolution(m) == target)
            .OrderByDescending(m => !string.IsNullOrEmpty(m.DecryptionKey))
            .ThenByDescending(m => m.Bitrate)
            .FirstOrDefault();
        if (exact is not null)
        {
            return exact;
        }

        // 2. 向下就近降级（小于等于目标的最高清晰度）
        PlaybackMedia? lowerOrEqual = list
            .Where(m => GetQualityScore(m) <= target)
            .OrderByDescending(GetQualityScore)
            .ThenByDescending(m => m.Bitrate)
            .FirstOrDefault();
        if (lowerOrEqual is not null)
        {
            return lowerOrEqual;
        }

        // 3. 向上就近兜底（所有流均高于目标时取最低的一个）
        return list
            .OrderBy(GetQualityScore)
            .ThenByDescending(m => m.Bitrate)
            .FirstOrDefault();
    }
}
