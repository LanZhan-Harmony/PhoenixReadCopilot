using System.Runtime.InteropServices;
using Mpv.Core.Enums;
using Mpv.Core.Interop;
using ZLogger;
using static Mpv.Core.Enums.MpvClientProperties;

namespace Mpv.Core;

public sealed partial class MpvClient
{
    /// <summary>
    /// 播放器关闭事件，应在此事件中释放客户端.
    /// </summary>
    public event EventHandler? Shutdown;

    /// <summary>
    /// 文件播放结束事件.
    /// </summary>
    public event EventHandler? ReachFileEnd;

    /// <summary>
    /// 文件开始加载事件.
    /// </summary>
    public event EventHandler? ReachFileLoading;

    /// <summary>
    /// 文件加载完成事件.（此时开始尝试播放，如果是网络文件，此时开始缓冲）
    /// </summary>
    public event EventHandler? ReachFileLoaded;

    /// <summary>
    /// 文件播放失败事件.
    /// </summary>
    public event EventHandler<MpvError>? FileFailed;

    private async void HandleEvent(MpvEvent @event)
    {
        switch (@event.EventId)
        {
            case MpvEventId.None:
                break;
            case MpvEventId.StartFile:
            {
                MpvEventStartFile startFile = Marshal.PtrToStructure<MpvEventStartFile>(
                    @event.DataPtr
                );
                Interlocked.Exchange(ref _currentPlaylistEntryId, startFile.PlaylistEntryId);
                Interlocked.Increment(ref _stateQuerySeq);
                _cachedDuration = default;
                ReachFileLoading?.Invoke(this, EventArgs.Empty);
                break;
            }
            case MpvEventId.EndFile:
            {
                MpvEventEndFile endFile = Marshal.PtrToStructure<MpvEventEndFile>(@event.DataPtr);
                if (endFile.PlaylistEntryId != Interlocked.Read(ref _currentPlaylistEntryId))
                {
                    break;
                }

                if (endFile.Reason == MpvEndFileReason.Eof)
                {
                    ReachFileEnd?.Invoke(this, EventArgs.Empty);
                }
                else if (endFile.Reason == MpvEndFileReason.Error)
                {
                    FileFailed?.Invoke(this, endFile.Error);
                }
                break;
            }
            case MpvEventId.LogMessage:
            {
                MpvEventLogMessage logMessage = Marshal.PtrToStructure<MpvEventLogMessage>(
                    @event.DataPtr
                );
                string text = logMessage.Text?.TrimEnd('\r', '\n') ?? string.Empty;
                switch (logMessage.LogLevel)
                {
                    case MpvLogLevel.Fatal:
                    case MpvLogLevel.Error:
                        _logger.ZLogError($"mpv level={logMessage.Level} msg={text}");
                        break;
                    case MpvLogLevel.Warn:
                        _logger.ZLogWarning($"mpv level={logMessage.Level} msg={text}");
                        break;
                    case MpvLogLevel.Info:
                        _logger.ZLogInformation($"mpv level={logMessage.Level} msg={text}");
                        break;
                    default:
                        _logger.ZLogDebug($"mpv level={logMessage.Level} msg={text}");
                        break;
                }
                break;
            }
            case MpvEventId.FileLoaded:
                ReachFileLoaded?.Invoke(this, EventArgs.Empty);
                break;
            case MpvEventId.Idle:
            case MpvEventId.Seek:
                await NotifyPlayerStateChangedAsync();
                break;
            case MpvEventId.PropertyChange:
                MpvEventProperty eventProp = Marshal.PtrToStructure<MpvEventProperty>(
                    @event.DataPtr
                );
                HandleObservePropertyChanged(eventProp);
                break;
            default:
                break;
        }
    }

    private async void HandleObservePropertyChanged(MpvEventProperty eventProp)
    {
        if (eventProp.DataPtr == nint.Zero)
        {
            return;
        }

        if (
            eventProp.Name == Pause
            || eventProp.Name == CoreIdle
            || eventProp.Name == PausedForCache
            || eventProp.Name == Seeking
            || eventProp.Name == EofReached
        )
        {
            await NotifyPlayerStateChangedAsync();
        }
        else if (eventProp.Name == Volume && eventProp.Format == MpvFormat.Double)
        {
            double volume = Marshal.PtrToStructure<double>(eventProp.DataPtr);
            SendNotify(MpvClientEventId.VolumeChanged, volume);
        }
        else if (eventProp.Name == Duration && eventProp.Format == MpvFormat.Double)
        {
            double duration = Marshal.PtrToStructure<double>(eventProp.DataPtr);
            _cachedDuration = duration > 0 ? duration : null;
            SendNotify(MpvClientEventId.DurationChanged, duration);
        }
        else if (eventProp.Name == TimePosition && eventProp.Format == MpvFormat.Double)
        {
            double position = Marshal.PtrToStructure<double>(eventProp.DataPtr);
            SendNotify(MpvClientEventId.PositionChanged, position);
        }
        else if (eventProp.Name == FullScreen)
        {
            MpvNode isFullScreen = Marshal.PtrToStructure<MpvNode>(eventProp.DataPtr);
            SendNotify(MpvClientEventId.FullScreenChanged, isFullScreen.Flag != 0);
        }
        else if (eventProp.Name == CompactOverlay)
        {
            MpvNode isOnTop = Marshal.PtrToStructure<MpvNode>(eventProp.DataPtr);
            SendNotify(MpvClientEventId.CompactOverlayChanged, isOnTop.Flag != 0);
        }
        else if (eventProp.Name == Speed && eventProp.Format == MpvFormat.Double)
        {
            double speed = Marshal.PtrToStructure<double>(eventProp.DataPtr);
            SendNotify(MpvClientEventId.SpeedChanged, speed);
        }
    }

    private async Task NotifyPlayerStateChangedAsync()
    {
        long seq = Interlocked.Increment(ref _stateQuerySeq);
        long entryId = Interlocked.Read(ref _currentPlaylistEntryId);
        try
        {
            MpvPlayerState state = await GetPlayerStateAsync();
            if (
                IsDisposed
                || seq != Interlocked.Read(ref _stateQuerySeq)
                || entryId != Interlocked.Read(ref _currentPlaylistEntryId)
            )
            {
                return;
            }

            SendNotify(MpvClientEventId.StateChanged, state);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"Failed to get player state");
        }
    }
}
