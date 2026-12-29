using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Contracts.Services;

/// <summary>
/// 有声听书本地精细进度与单书偏好音色存储服务契约（按用户账号隔离）.
/// </summary>
public interface IAudiobookStoreService
{
    /// <summary>
    /// 读取指定有声书的本地精细收听进度.
    /// </summary>
    Task<AudiobookListeningProgress?> GetProgressAsync(
        string audiobookId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 保存指定有声书的本地精细收听进度.
    /// </summary>
    Task SaveProgressAsync(
        AudiobookListeningProgress progress,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 读取指定有声书的上次偏好音色 ID（无记录返回 null）.
    /// </summary>
    Task<int?> GetPreferredToneIdAsync(
        string audiobookId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// 保存指定有声书的偏好音色 ID.
    /// </summary>
    Task SavePreferredToneIdAsync(
        string audiobookId,
        int toneId,
        CancellationToken cancellationToken = default
    );
}
