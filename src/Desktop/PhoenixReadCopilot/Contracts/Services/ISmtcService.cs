using Windows.Media;

namespace PhoenixReadCopilot.Contracts.Services;

/// <summary>
/// 系统媒体传输控件（SMTC）服务契约.
/// </summary>
internal interface ISmtcService : IDisposable
{
    /// <summary>
    /// 系统请求播放或暂停时触发.
    /// </summary>
    event EventHandler? PlayPauseRequested;

    /// <summary>
    /// 系统请求切换上一集时触发.
    /// </summary>
    event EventHandler? PreviousRequested;

    /// <summary>
    /// 系统请求切换下一集时触发.
    /// </summary>
    event EventHandler? NextRequested;

    /// <summary>
    /// 系统请求跳转到指定播放位置时触发.
    /// </summary>
    event EventHandler<TimeSpan>? SeekRequested;

    /// <summary>
    /// 绑定窗口句柄并初始化 SMTC.
    /// </summary>
    void Initialize(nint windowHandle);

    /// <summary>
    /// 更新 SMTC 展示的媒体信息与封面.
    /// </summary>
    void UpdateMedia(
        Uri? coverUri,
        string title,
        string? subtitle = null,
        int position = 0,
        int duration = 0
    );

    /// <summary>
    /// 更新 SMTC 播放状态.
    /// </summary>
    void UpdatePlaybackStatus(MediaPlaybackStatus status);

    /// <summary>
    /// 更新 SMTC 上一集 / 下一集按钮可用状态.
    /// </summary>
    void UpdateNavigationState(bool canPlayPrevious, bool canPlayNext);

    /// <summary>
    /// 更新 SMTC 时间轴进度.
    /// </summary>
    void UpdateTimeline(int position, int duration, bool force = false);

    /// <summary>
    /// 清空并释放当前 SMTC 状态与封面流.
    /// </summary>
    void Reset();
}
