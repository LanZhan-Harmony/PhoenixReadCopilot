using Mpv.Core.Interop;
using static Mpv.Core.Enums.MpvClientProperties;

namespace Mpv.Core;

public sealed partial class MpvClient
{
    /// <summary>
    /// 获取全屏状态.
    /// </summary>
    /// <returns>是否全屏.</returns>
    public async Task<bool> GetFullScreenStateAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, FullScreen, MpvFormat.Flag, out node)
        );
        ThrowIfFailed(errorCode, "Mpv | get fullscreen failed");
        return node.Flag != 0;
    }

    /// <summary>
    /// 设置全屏模式.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetFullScreenStateAsync(bool isFullScreen)
    {
        MpvError errorCode = MpvError.Success;
        MpvNode onTopNode = new(false);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(
                _handle,
                CompactOverlay,
                MpvFormat.Flag,
                ref onTopNode
            )
        );
        ThrowIfFailed(errorCode, "Mpv | set FullScreen/ontop failed");

        MpvNode node = new(isFullScreen);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, FullScreen, MpvFormat.Flag, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set FullScreen/fullscreen failed");
    }

    /// <summary>
    /// 获取小窗状态.
    /// </summary>
    /// <returns>是否小窗.</returns>
    public async Task<bool> GetCompactOverlayStateAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, CompactOverlay, MpvFormat.Flag, out node)
        );
        ThrowIfFailed(errorCode, "Mpv | get ontop failed");
        return node.Flag != 0;
    }

    /// <summary>
    /// 设置小窗置顶模式.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetCompactOverlayStateAsync(bool isCompactOverlay)
    {
        MpvError errorCode = MpvError.Success;
        MpvNode fsNode = new(false);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, "fullscreen", MpvFormat.Flag, ref fsNode)
        );
        ThrowIfFailed(errorCode, "Mpv | Set CompactOverlay/fullscreen failed");

        MpvNode onTopNode = new(isCompactOverlay);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, "ontop", MpvFormat.Flag, ref onTopNode)
        );
        ThrowIfFailed(errorCode, "Mpv | Set CompactOverlay/ontop failed");
    }
}
