using System.Globalization;
using Mpv.Core.Enums;
using Mpv.Core.Interop;
using Mpv.Core.Models;
using static Mpv.Core.Enums.MpvClientProperties;

namespace Mpv.Core;

public sealed partial class MpvClient
{
    /// <summary>
    /// 播放指定路径的文件.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task PlayAsync(string filePath, MpvPlayOptions? options = null)
    {
        string normalizedPath = NormalizeMediaPath(filePath);
        Interlocked.Increment(ref _stateQuerySeq);
        Volatile.Write(ref _preloadedPlaylistUrl, null);
        _cachedDuration = default;
        _cachedSnapshot = new(normalizedPath, options);

        MpvError errorCode = MpvError.Success;
        string? failedMessage = null;
        await Task.Run(() =>
        {
            (errorCode, failedMessage, List<string> commandArgs) = ApplyPlayOptionsAndBuildArgs(
                normalizedPath,
                options
            );
            if (errorCode != MpvError.Success)
            {
                return;
            }

            MpvNative.SetCommand(_handle, ["playlist-clear", null]);

            if (options?.StartPaused == true)
            {
                MpvNode pauseBeforeNode = new(true);
                MpvNative.SetProperty(_handle, Pause, MpvFormat.Flag, ref pauseBeforeNode);
            }

            // 使用数组形式的命令 (mpv_command) 而非字符串命令 (mpv_command_string)
            // 数组形式不需要转义特殊字符，可正确处理 URL 中的引号等字符，末尾必须以 null 结尾
            errorCode = MpvNative.SetCommand(_handle, [.. commandArgs, null]);
            if (errorCode != MpvError.Success)
            {
                failedMessage = "Mpv | loadfile failed";
                return;
            }

            ApplyGlobalPlaybackProperties(options, async: false);
        });
        ThrowIfFailed(errorCode, failedMessage ?? "Mpv | loadfile failed");
    }

    /// <summary>
    /// 同步快速切换或加载媒体（无 async/await 让渡 UI 线程，优先命中已预加载的播放列表项）.
    /// </summary>
    public void PlayFast(string filePath, MpvPlayOptions? options = null)
    {
        string normalizedPath = NormalizeMediaPath(filePath);
        Interlocked.Increment(ref _stateQuerySeq);
        string? preloadedUrl = Interlocked.Exchange(ref _preloadedPlaylistUrl, null);
        _cachedDuration = default;
        _cachedSnapshot = new(normalizedPath, options);

        if (
            string.Equals(preloadedUrl, normalizedPath, StringComparison.Ordinal)
            && options?.StartPosition is null or <= 0
        )
        {
            if (options?.WindowHandle is { } wid && wid != _lastWindowHandle)
            {
                MpvNode widNode = new(wid.ToInt64());
                ThrowIfFailed(
                    MpvNative.SetOption(_handle, "wid", MpvFormat.Int64, ref widNode),
                    "Mpv | set wid failed"
                );
                _lastWindowHandle = wid;
            }

            ThrowIfFailed(
                MpvNative.SetCommandAsync(_handle, 0, ["playlist-next", "weak", null]),
                "Mpv | playlist-next failed"
            );

            ApplyGlobalPlaybackProperties(options, async: true);
            MpvNative.SetCommandAsync(_handle, 0, ["playlist-clear", null]);
            return;
        }

        (MpvError errorCode, string? failedMessage, List<string> commandArgs) =
            ApplyPlayOptionsAndBuildArgs(normalizedPath, options);
        ThrowIfFailed(errorCode, failedMessage ?? "Mpv | apply play options failed");

        if (options?.StartPaused == true)
        {
            MpvNode pauseBeforeNode = new(true);
            MpvNative.SetPropertyAsync(_handle, 0, Pause, MpvFormat.Flag, ref pauseBeforeNode);
        }

        MpvNative.SetCommandAsync(_handle, 0, ["playlist-clear", null]);
        ThrowIfFailed(
            MpvNative.SetCommandAsync(_handle, 0, [.. commandArgs, null]),
            "Mpv | loadfile async failed"
        );
        ApplyGlobalPlaybackProperties(options, async: true);
    }

    /// <summary>
    /// 检查指定地址是否已在当前播放列表末尾预加载.
    /// </summary>
    public bool HasPreloadedUrl(string filePath) =>
        string.Equals(
            Volatile.Read(ref _preloadedPlaylistUrl),
            NormalizeMediaPath(filePath),
            StringComparison.Ordinal
        );

    /// <summary>
    /// 后台将下一集追加到播放列表以配合 prefetch-playlist 预缓冲.
    /// </summary>
    public async Task PreloadNextAsync(
        string filePath,
        string? referer = null,
        string? decryptionKey = null
    )
    {
        if (IsDisposed || string.IsNullOrEmpty(filePath))
        {
            return;
        }

        string normalizedPath = NormalizeMediaPath(filePath);
        if (
            string.Equals(
                Volatile.Read(ref _preloadedPlaylistUrl),
                normalizedPath,
                StringComparison.Ordinal
            )
        )
        {
            return;
        }

        long seq = Interlocked.Read(ref _stateQuerySeq);
        MpvError errorCode = MpvError.Success;
        await Task.Run(() =>
        {
            if (IsDisposed || seq != Interlocked.Read(ref _stateQuerySeq))
            {
                return;
            }

            MpvNative.SetCommand(_handle, ["playlist-clear", null]);

            if (!string.IsNullOrEmpty(referer))
            {
                MpvNative.SetOptionString(_handle, "referrer", referer);
            }

            if (!string.IsNullOrEmpty(decryptionKey))
            {
                MpvNative.SetOptionString(
                    _handle,
                    "demuxer-lavf-o",
                    $"decryption_key={decryptionKey}"
                );
            }

            if (IsDisposed || seq != Interlocked.Read(ref _stateQuerySeq))
            {
                return;
            }

            errorCode = MpvNative.SetCommand(_handle, ["loadfile", normalizedPath, "append", null]);
            if (errorCode == MpvError.Success && seq == Interlocked.Read(ref _stateQuerySeq))
            {
                Volatile.Write(ref _preloadedPlaylistUrl, normalizedPath);
            }
        });

        if (errorCode != MpvError.Success && !IsDisposed)
        {
            ThrowIfFailed(errorCode, "Mpv | preload loadfile append failed");
        }
    }

    /// <summary>
    /// 快速向 MPV 队列发送停止指令而不阻塞调用线程.
    /// </summary>
    public void StopFast()
    {
        Interlocked.Increment(ref _stateQuerySeq);
        Volatile.Write(ref _preloadedPlaylistUrl, null);
        if (!IsDisposed)
        {
            MpvNative.SetCommandAsync(_handle, 0, ["stop", null]);
        }
    }

    private static string NormalizeMediaPath(string filePath)
    {
        if (Uri.TryCreate(filePath, UriKind.Absolute, out Uri? uri) && uri.IsFile)
        {
            return uri.LocalPath.Replace("\\", "/");
        }

        if (!Uri.IsWellFormedUriString(filePath, UriKind.Absolute))
        {
            return filePath.Replace("\\", "/");
        }

        return filePath;
    }

    private (
        MpvError ErrorCode,
        string? FailedMessage,
        List<string> CommandArgs
    ) ApplyPlayOptionsAndBuildArgs(string normalizedPath, MpvPlayOptions? options)
    {
        List<string> commandArgs = ["loadfile", normalizedPath, "replace", "0"];
        List<string> commandOptions = [];

        if (options is null)
        {
            return (MpvError.Success, null, commandArgs);
        }

        if (options.WindowHandle is { } wid && wid != _lastWindowHandle)
        {
            MpvNode node = new(wid.ToInt64());
            MpvError err = MpvNative.SetOption(_handle, "wid", MpvFormat.Int64, ref node);
            if (err != MpvError.Success)
            {
                return (err, "Mpv | set wid failed", commandArgs);
            }

            _lastWindowHandle = wid;
        }

        if (options.EnableYtdl is not null)
        {
            MpvError err = MpvNative.SetOptionString(
                _handle,
                "ytdl",
                options.EnableYtdl.Value ? "yes" : "no"
            );
            // 未编译 Lua（ytdl_hook）时 mpv 不存在 ytdl 选项，视为已禁用并忽略 OptionNotFound
            if (err is not MpvError.Success and not MpvError.OptionNotFound)
            {
                return (err, "Mpv | set ytdl failed", commandArgs);
            }
        }

        if (options.EnableCookies is not null)
        {
            MpvError err = MpvNative.SetOptionString(
                _handle,
                "cookies",
                options.EnableCookies.Value ? "yes" : "no"
            );
            if (err != MpvError.Success)
            {
                return (err, "Mpv | set cookies failed", commandArgs);
            }
        }

        if (!string.IsNullOrEmpty(options.UserAgent))
        {
            MpvError err = MpvNative.SetOptionString(_handle, "user-agent", options.UserAgent);
            if (err != MpvError.Success)
            {
                return (err, "Mpv | set user-agent failed", commandArgs);
            }
        }

        if (!string.IsNullOrEmpty(options.Referer))
        {
            MpvError err = MpvNative.SetOptionString(_handle, "referrer", options.Referer);
            if (err != MpvError.Success)
            {
                return (err, "Mpv | set referrer failed", commandArgs);
            }
        }

        if (options.HttpHeaders is { Count: > 0 })
        {
            string[] headers = [.. options.HttpHeaders.Select(kvp => $"{kvp.Key}: {kvp.Value}")];
            string headerStr = string.Join(",", headers);
            MpvError err = MpvNative.SetOptionString(_handle, "http-header-fields", headerStr);
            if (err != MpvError.Success)
            {
                return (err, "Mpv | set http-header-fields failed", commandArgs);
            }
        }

        if (!string.IsNullOrEmpty(options.DecryptionKey))
        {
            string lavfOpts = $"decryption_key={options.DecryptionKey}";
            MpvError err = MpvNative.SetOptionString(_handle, "demuxer-lavf-o", lavfOpts);
            if (err != MpvError.Success)
            {
                return (err, "Mpv | set demuxer-lavf-o failed", commandArgs);
            }
        }

        if (options.StartPosition is > 0)
        {
            commandOptions.Add(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"start={options.StartPosition.Value:0.###}"
                )
            );
        }

        if (!string.IsNullOrEmpty(options.ExtraAudioUrl))
        {
            commandOptions.Add($"audio-file=\"{options.ExtraAudioUrl}\"");
        }

        if (commandOptions.Count > 0)
        {
            commandArgs.Add(string.Join(',', commandOptions));
        }

        return (MpvError.Success, null, commandArgs);
    }

    // volume/speed/pause 通过全局属性下发，避免写入 loadfile 文件级选项栈导致切集后被还原为默认值
    private void ApplyGlobalPlaybackProperties(MpvPlayOptions? options, bool async)
    {
        if (options is null)
        {
            return;
        }

        if (options.InitialVolume is { } vol)
        {
            SetFlagOrDoubleProperty(Volume, MpvFormat.Double, new(Math.Clamp(vol, 0, 100)));
        }

        if (options.InitialSpeed is { } spd)
        {
            SetFlagOrDoubleProperty(Speed, MpvFormat.Double, new(Math.Clamp(spd, 0.01, 100)));
        }

        SetFlagOrDoubleProperty(Pause, MpvFormat.Flag, new(options.StartPaused == true));

        void SetFlagOrDoubleProperty(string name, MpvFormat format, MpvNode node)
        {
            if (async)
            {
                MpvNative.SetPropertyAsync(_handle, 0, name, format, ref node);
            }
            else
            {
                MpvNative.SetProperty(_handle, name, format, ref node);
            }
        }
    }

    /// <summary>
    /// 使播放器暂停.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task PauseAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(true);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Pause, MpvFormat.Flag, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set pause failed");
    }

    /// <summary>
    /// 使播放器恢复播放.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task ResumeAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(false);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Pause, MpvFormat.Flag, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set pause failed");
    }

    /// <summary>
    /// 重新播放当前文件.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task ReplayAsync(double startPos = 0d)
    {
        if (_cachedSnapshot is null)
        {
            throw new InvalidOperationException("Replay failed, please play a file first.");
        }

        if (startPos > 0)
        {
            _cachedSnapshot.Options ??= new MpvPlayOptions();
            _cachedSnapshot.Options.StartPosition = startPos;
        }

        await PlayAsync(_cachedSnapshot.FilePath!, _cachedSnapshot.Options);
    }

    /// <summary>
    /// 停止播放.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task StopAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(true);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Stop, MpvFormat.Flag, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set stop failed");
    }

    /// <summary>
    /// 获取当前播放器状态.
    /// </summary>
    /// <returns>播放器状态.</returns>
    public async Task<MpvPlayerState> GetPlayerStateAsync()
    {
        MpvPlayerState state = MpvPlayerState.Paused;
        MpvError errorCode = MpvError.Success;
        string? failedProperty = null;

        await Task.Run(() =>
        {
            bool GetFlag(string propertyName)
            {
                MpvError code = MpvNative.GetProperty(
                    _handle,
                    propertyName,
                    MpvFormat.Flag,
                    out MpvNode result
                );
                if (code is MpvError.PropertyUnavailable or MpvError.PropertyNotFound)
                {
                    return false;
                }

                if (code != MpvError.Success)
                {
                    errorCode = code;
                    failedProperty = propertyName;
                    return false;
                }

                return result.Flag != 0;
            }

            if (!GetFlag(CoreIdle) && errorCode == MpvError.Success)
            {
                state = MpvPlayerState.Playing;
                return;
            }

            if (errorCode != MpvError.Success)
            {
                return;
            }

            if (GetFlag(PausedForCache))
            {
                state = MpvPlayerState.Buffering;
                return;
            }

            if (errorCode != MpvError.Success)
            {
                return;
            }

            if (GetFlag(Seeking))
            {
                state = MpvPlayerState.Seeking;
                return;
            }

            if (errorCode != MpvError.Success)
            {
                return;
            }

            if (GetFlag(EofReached))
            {
                state = MpvPlayerState.End;
                return;
            }

            if (errorCode != MpvError.Success)
            {
                return;
            }

            if (GetFlag(IdleActive))
            {
                state = MpvPlayerState.Idle;
            }
        });

        ThrowIfFailed(errorCode, $"Mpv | get {failedProperty} failed");
        return state;
    }

    /// <summary>
    /// 获取当前播放位置.
    /// </summary>
    /// <returns>播放位置（秒）.</returns>
    public async Task<double> GetCurrentPositionAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, TimePosition, MpvFormat.Double, out result)
        );
        ThrowIfFailed(errorCode, "Mpv | get time-pos failed");
        return result.DoubleValue;
    }

    /// <summary>
    /// 设置当前播放位置.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetCurrentPositionAsync(double position)
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(position);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, TimePosition, MpvFormat.Double, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set time-pos failed");
    }

    /// <summary>
    /// 获取当前播放文件的时长.
    /// </summary>
    /// <returns>时长（秒）</returns>
    public async Task<double> GetDurationAsync()
    {
        if (_cachedDuration is null)
        {
            MpvError errorCode = MpvError.Success;
            MpvNode result = new();
            await Task.Run(() =>
                errorCode = MpvNative.GetProperty(_handle, Duration, MpvFormat.Double, out result)
            );
            ThrowIfFailed(errorCode, "Mpv | get duration failed");
            _cachedDuration = result.DoubleValue;
        }

        return _cachedDuration.Value;
    }

    /// <summary>
    /// 获取当前播放文件的音量.
    /// </summary>
    /// <returns>音量.</returns>
    public async Task<double> GetVolumeAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, Volume, MpvFormat.Double, out result)
        );
        ThrowIfFailed(errorCode, "Mpv | get volume failed");
        return result.DoubleValue;
    }

    /// <summary>
    /// 设置音量.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the volume value is less than 0 or greater than 100.</exception>
    public async Task SetVolumeAsync(double volume)
    {
        if (volume is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(volume),
                "Volume must be between 0 and 100."
            );
        }

        MpvError errorCode = MpvError.Success;
        MpvNode node = new(volume);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Volume, MpvFormat.Double, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set volume failed");
    }

    /// <summary>
    /// 获取当前播放速度.
    /// </summary>
    /// <returns>播放速度.</returns>
    public async Task<double> GetSpeedAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, Speed, MpvFormat.Double, out result)
        );
        ThrowIfFailed(errorCode, "Mpv | get speed failed");
        return result.DoubleValue;
    }

    /// <summary>
    /// 设置播放速度.
    /// </summary>
    /// <param name="speed">播放速度.</param>
    /// <returns><see cref="Task"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the speed value is less than 0.01 or greater than 100.</exception>
    public async Task SetSpeedAsync(double speed)
    {
        if (speed is < 0.01 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(speed),
                "Speed must be between 0.01 and 100."
            );
        }

        MpvError errorCode = MpvError.Success;
        MpvNode node = new(speed);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Speed, MpvFormat.Double, ref node)
        );
        ThrowIfFailed(errorCode, "Mpv | set speed failed");
    }

    /// <summary>
    /// 截图并保存到指定文件路径.
    /// </summary>
    /// <param name="filePath">输出文件路径.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task TakeScreenshotAsync(string filePath)
    {
        MpvError errorCode = MpvError.Success;
        await Task.Run(() =>
            errorCode = MpvNative.SetCommand(
                _handle,
                ["screenshot-to-file", filePath, "subtitles", null]
            )
        );
        ThrowIfFailed(errorCode, "Mpv | screenshot-to-file failed");
    }
}
