using FluentResults;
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
        if (!Uri.IsWellFormedUriString(filePath, UriKind.Absolute))
        {
            filePath = filePath.Replace("\\", "/");
        }

        _cachedDuration = default;
        _cachedSnapshot = new(filePath, options);
        MpvError errorCode = MpvError.Success;
        // 使用数组形式的命令参数，不需要引号包裹，filePath 作为独立参数传递
        // 避免 URL 中的特殊字符（如引号）导致解析问题
        List<string> commandArgs = ["loadfile", filePath, "replace", "0"];
        List<string> commandOptions = [];

        if (options is not null)
        {
            if (options.WindowHandle is not null)
            {
                MpvNode node = new(options.WindowHandle.Value.ToInt64());
                await Task.Run(() =>
                    errorCode = MpvNative.SetOption(_handle, "wid", MpvFormat.Int64, ref node)
                );
                ThrowIfFailed(errorCode, "Mpv | set wid failed");
            }

            if (options.EnableYtdl is not null)
            {
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(
                        _handle,
                        "ytdl",
                        options.EnableYtdl.Value ? "yes" : "no"
                    )
                );
                ThrowIfFailed(errorCode, "Mpv | set ytdl failed");
            }

            if (options.EnableCookies is not null)
            {
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(
                        _handle,
                        "cookies",
                        options.EnableCookies.Value ? "yes" : "no"
                    )
                );
                ThrowIfFailed(errorCode, "Mpv | set cookies failed");
            }

            if (!string.IsNullOrEmpty(options.UserAgent))
            {
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(_handle, "user-agent", options.UserAgent)
                );
                ThrowIfFailed(errorCode, "Mpv | set user-agent failed");
            }

            if (options.HttpHeaders is not null)
            {
                string[] headers =
                [
                    .. options.HttpHeaders.Select(kvp => $"{kvp.Key}: {kvp.Value}"),
                ];
                string headerStr = string.Join("\n", headers);
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(_handle, "http-header-fields", headerStr)
                );
            }

            if (options.StartPosition is not null)
            {
                commandOptions.Add($"start={Math.Round(options.StartPosition.Value)}");
            }

            if (options.InitialVolume is not null)
            {
                commandOptions.Add($"volume={Math.Round(options.InitialVolume.Value)}");
            }

            if (options.InitialSpeed is not null)
            {
                commandOptions.Add($"speed={Math.Round(options.InitialSpeed.Value)}");
            }

            if (!string.IsNullOrEmpty(options.ExtraAudioUrl))
            {
                commandOptions.Add($"audio-file=\"{options.ExtraAudioUrl}\"");
            }
        }

        if (commandOptions.Count > 0)
        {
            string optionStr = string.Join(',', commandOptions);
            commandArgs.Add(optionStr);
        }

        // 使用数组形式的命令 (mpv_command) 而非字符串命令 (mpv_command_string)
        // 数组形式不需要转义特殊字符，可正确处理 URL 中的引号等字符
        await Task.Run(() => errorCode = MpvNative.SetCommand(_handle, [.. commandArgs]));
        ThrowIfFailed(errorCode, "Mpv | loadfile failed");
    }

    /// <summary>
    /// 使播放器暂停.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> PauseAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(true);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Pause, MpvFormat.Flag, ref node)
        );
        return WrapAsResult(errorCode, "Mpv | set pause failed");
    }

    /// <summary>
    /// 使播放器恢复播放.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> ResumeAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(false);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Pause, MpvFormat.Flag, ref node)
        );
        return WrapAsResult(errorCode, "Mpv | set pause failed");
    }

    /// <summary>
    /// 重新播放当前文件.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> ReplayAsync(double startPos = 0d)
    {
        if (_cachedSnapshot is null)
        {
            return Result.Fail("Replay failed, please play a file first.");
        }

        if (startPos > 0)
        {
            _cachedSnapshot.Options ??= new MpvPlayOptions();
            _cachedSnapshot.Options.StartPosition = startPos;
        }

        try
        {
            await PlayAsync(_cachedSnapshot.FilePath!, _cachedSnapshot.Options);
        }
        catch (Exception ex)
        {
            return Result.Fail(new Error("Replay failed").CausedBy(ex));
        }

        return Result.Ok();
    }

    /// <summary>
    /// 停止播放.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> StopAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(true);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Stop, MpvFormat.Flag, ref node)
        );
        return WrapAsResult(errorCode, "Mpv | set stop failed");
    }

    /// <summary>
    /// 获取当前是否为暂停状态.
    /// </summary>
    /// <returns>是否暂停.</returns>
    public async Task<Result<MpvPlayerState>> GetPlayerStateAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, CoreIdle, MpvFormat.Flag, out result)
        );
        Result stateResult = WrapAsResult(errorCode, "Mpv | get core-idle failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        bool isCoreIdle = result.Flag != 0;
        if (!isCoreIdle)
        {
            return MpvPlayerState.Playing;
        }

        result = new MpvNode();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, PausedForCache, MpvFormat.Flag, out result)
        );
        stateResult = WrapAsResult(errorCode, "Mpv | get paused-for-cache failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        bool isBuffering = result.Flag != 0;
        if (isBuffering)
        {
            return MpvPlayerState.Buffering;
        }

        result = new MpvNode();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, Seeking, MpvFormat.Flag, out result)
        );
        stateResult = WrapAsResult(errorCode, "Mpv | get seeking failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        bool isSeeking = result.Flag != 0;
        if (isSeeking)
        {
            return MpvPlayerState.Seeking;
        }

        result = new MpvNode();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, EofReached, MpvFormat.Flag, out result)
        );
        stateResult = WrapAsResult(errorCode, "Mpv | get eof-reached failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        bool isEnd = result.Flag != 0;
        if (isEnd)
        {
            return MpvPlayerState.End;
        }

        result = new MpvNode();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, IdleActive, MpvFormat.Flag, out result)
        );
        stateResult = WrapAsResult(errorCode, "Mpv | get idle-active failed");
        if (stateResult.IsFailed)
        {
            return stateResult;
        }

        bool isIdle = result.Flag != 0;
        if (isIdle)
        {
            return MpvPlayerState.Idle;
        }

        return MpvPlayerState.Paused;
    }

    /// <summary>
    /// 获取当前播放位置.
    /// </summary>
    /// <returns>播放位置（秒）.</returns>
    public async Task<Result<double>> GetCurrentPositionAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, TimePosition, MpvFormat.Double, out result)
        );
        Result positionResult = WrapAsResult(errorCode, "Mpv | get time-pos failed");
        if (positionResult.IsFailed)
        {
            return positionResult;
        }

        return result.DoubleValue;
    }

    /// <summary>
    /// 设置当前播放位置.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task<Result> SetCurrentPositionAsync(double position)
    {
        MpvError errorCode = MpvError.Success;
        MpvNode node = new(position);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, TimePosition, MpvFormat.Double, ref node)
        );
        return WrapAsResult(errorCode, "Mpv | set time-pos failed");
    }

    /// <summary>
    /// 获取当前播放文件的时长.
    /// </summary>
    /// <returns>时长（秒）</returns>
    public async Task<Result<double>> GetDurationAsync()
    {
        if (_cachedDuration is null)
        {
            MpvError errorCode = MpvError.Success;
            MpvNode result = new();
            await Task.Run(() =>
                errorCode = MpvNative.GetProperty(_handle, Duration, MpvFormat.Double, out result)
            );
            Result durationResult = WrapAsResult(errorCode, "Mpv | get duration failed");
            if (durationResult.IsFailed)
            {
                return durationResult;
            }

            _cachedDuration = result.DoubleValue;
        }

        return _cachedDuration.Value;
    }

    /// <summary>
    /// 获取当前播放文件的音量.
    /// </summary>
    /// <returns></returns>
    public async Task<Result<double>> GetVolumeAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, Volume, MpvFormat.Double, out result)
        );
        Result volumeResult = WrapAsResult(errorCode, "Mpv | get volume failed");
        if (volumeResult.IsFailed)
        {
            return volumeResult;
        }

        return result.DoubleValue;
    }

    /// <summary>
    /// 设置音量.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the volume value is less than 0 or greater than 100.</exception>
    public async Task<Result> SetVolumeAsync(double volume)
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
        return WrapAsResult(errorCode, "Mpv | set volume failed");
    }

    /// <summary>
    /// 获取当前播放速度.
    /// </summary>
    /// <returns>播放速度.</returns>
    public async Task<Result<double>> GetSpeedAsync()
    {
        MpvError errorCode = MpvError.Success;
        MpvNode result = new();
        await Task.Run(() =>
            errorCode = MpvNative.GetProperty(_handle, Speed, MpvFormat.Double, out result)
        );
        Result speedResult = WrapAsResult(errorCode, "Mpv | get speed failed");
        if (speedResult.IsFailed)
        {
            return speedResult;
        }

        return result.DoubleValue;
    }

    /// <summary>
    /// 设置播放速度.
    /// </summary>
    /// <param name="speed">播放速度.</param>
    /// <returns><see cref="Task"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    public async Task<Result> SetSpeedAsync(double speed)
    {
        if (speed is < 0.01 or > 100)
        {
            return Result.Fail("Speed must be between 0.01 and 100.");
        }

        MpvError errorCode = MpvError.Success;
        MpvNode node = new(speed);
        await Task.Run(() =>
            errorCode = MpvNative.SetProperty(_handle, Speed, MpvFormat.Double, ref node)
        );
        return WrapAsResult(errorCode, "Mpv | set speed failed");
    }
}
