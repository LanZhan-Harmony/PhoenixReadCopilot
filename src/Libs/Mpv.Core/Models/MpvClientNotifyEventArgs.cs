using Mpv.Core.Enums;

namespace Mpv.Core.Models;

/// <summary>
/// MPV 客户端通知事件参数.
/// </summary>
public sealed class MpvClientNotifyEventArgs(MpvClientEventId id, object? data = null) : EventArgs
{
    /// <summary>
    /// 事件 ID.
    /// </summary>
    public MpvClientEventId Id { get; set; } = id;

    /// <summary>
    /// 数据.
    /// </summary>
    public object? Data { get; set; } = data;
}
