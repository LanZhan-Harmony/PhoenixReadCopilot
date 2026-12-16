using FluentResults;
using Mpv.Core.Interop;
using static Mpv.Core.Enums.MpvClientProperties;

namespace Mpv.Core;

public sealed partial class MpvClient
{
    /// <summary>
    /// 获取全屏状态.
    /// </summary>
    /// <returns>是否全屏.</returns>
    public async Task<Result<bool>> GetFullScreenStateAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, FullScreen, MpvFormat.Flag, out node)
        );
        Result stateResult = WrapAsResult(errorCode, "Mpv | get fullscreen failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        return node.Flag != 0;
    }

    /// <summary>
    /// 设置全屏模式.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> SetFullScreenStateAsync(bool isFullScreen)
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
        Result stateResult = WrapAsResult(errorCode, "Mpv | set FullScreen/ontop failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        MpvNode node = new(isFullScreen);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, FullScreen, MpvFormat.Flag, ref node)
        );
        return WrapAsResult(errorCode, "Mpv | set FullScreen/fullscreen failed");
    }

    /// <summary>
    /// 获取小窗状态.
    /// </summary>
    /// <returns>是否小窗.</returns>
    public async Task<Result<bool>> GetCompactOverlayStateAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, CompactOverlay, MpvFormat.Flag, out node)
        );
        Result stateResult = WrapAsResult(errorCode, "Mpv | get ontop failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        return node.Flag != 0;
    }

    /// <summary>
    /// 设置小窗置顶模式.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> SetCompactOverlayStateAsync(bool isCompactOverlay)
    {
        MpvError errorCode = MpvError.Success;
        MpvNode fsNode = new(false);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, "fullscreen", MpvFormat.Flag, ref fsNode)
        );
        Result stateResult = WrapAsResult(errorCode, "Mpv | Set CompactOverlay/fullscreen failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        MpvNode onTopNode = new(isCompactOverlay);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, "ontop", MpvFormat.Flag, ref onTopNode)
        );
        return WrapAsResult(errorCode, "Mpv | Set CompactOverlay/ontop failed");
    }
}
