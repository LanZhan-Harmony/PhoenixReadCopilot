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
        if (Uri.TryCreate(filePath, UriKind.Absolute, out Uri? uri) && uri.IsFile)
        {
            filePath = uri.LocalPath.Replace("\\", "/");
        }
        else if (!Uri.IsWellFormedUriString(filePath, UriKind.Absolute))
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

            if (!string.IsNullOrEmpty(options.Referer))
            {
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(_handle, "referrer", options.Referer)
                );
                ThrowIfFailed(errorCode, "Mpv | set referrer failed");
            }

            if (options.HttpHeaders is { Count: > 0 })
            {
                string[] headers =
                [
                    .. options.HttpHeaders.Select(kvp => $"{kvp.Key}: {kvp.Value}"),
                ];
                string headerStr = string.Join(",", headers);
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(_handle, "http-header-fields", headerStr)
                );
                ThrowIfFailed(errorCode, "Mpv | set http-header-fields failed");
            }

            if (!string.IsNullOrEmpty(options.DecryptionKey))
            {
                string lavfOpts = $"decryption_key={options.DecryptionKey}";
                await Task.Run(() =>
                    errorCode = MpvNative.SetOptionString(_handle, "demuxer-lavf-o", lavfOpts)
                );
                ThrowIfFailed(errorCode, "Mpv | set demuxer-lavf-o failed");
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

            if (options.InitialVolume is not null)
            {
                double clampedVol = Math.Clamp(options.InitialVolume.Value, 0, 100);
                commandOptions.Add(
                    string.Create(CultureInfo.InvariantCulture, $"volume={clampedVol:0.##}")
                );
            }

            if (options.InitialSpeed is not null)
            {
                commandOptions.Add(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"speed={options.InitialSpeed.Value:0.##}"
                    )
                );
            }

            if (options.StartPaused is { } startPaused)
            {
                commandOptions.Add(startPaused ? "pause=yes" : "pause=no");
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
        // 数组形式不需要转义特殊字符，可正确处理 URL 中的引号等字符，末尾必须以 null 结尾
        await Task.Run(() => errorCode = MpvNative.SetCommand(_handle, [.. commandArgs, null]));
        ThrowIfFailed(errorCode, "Mpv | loadfile failed");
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
        async Task<bool> GetFlagPropertyAsync(string propertyName)
        {
            MpvError errorCode = MpvError.Success;
            MpvNode result = new();
            await Task.Run(() =>
                errorCode = MpvNative.GetProperty(_handle, propertyName, MpvFormat.Flag, out result)
            );
            if (errorCode is MpvError.PropertyUnavailable or MpvError.PropertyNotFound)
            {
                return false;
            }

            ThrowIfFailed(errorCode, $"Mpv | get {propertyName} failed");
            return result.Flag != 0;
        }

        if (!await GetFlagPropertyAsync(CoreIdle))
        {
            return MpvPlayerState.Playing;
        }

        if (await GetFlagPropertyAsync(PausedForCache))
        {
            return MpvPlayerState.Buffering;
        }

        if (await GetFlagPropertyAsync(Seeking))
        {
            return MpvPlayerState.Seeking;
        }

        if (await GetFlagPropertyAsync(EofReached))
        {
            return MpvPlayerState.End;
        }

        if (await GetFlagPropertyAsync(IdleActive))
        {
            return MpvPlayerState.Idle;
        }

        return MpvPlayerState.Paused;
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
