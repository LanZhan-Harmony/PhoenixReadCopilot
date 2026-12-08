using PhoenixReadApi;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 分享服务接口，提供分享链接创建能力.
/// </summary>
public interface IShareService
{
    /// <summary>
    /// 创建分享链接（支持短剧、短视频/合集分集或社区图文帖）.
    /// </summary>
    Task<ShareLink> CreateShareLinkAsync(
        ShareTarget target,
        CancellationToken cancellationToken = default
    );
}
