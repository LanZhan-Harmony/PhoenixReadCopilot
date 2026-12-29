using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Mpv.Core;
using Mpv.Core.Enums;
using Mpv.Core.Interop;
using Mpv.Core.Models;
using Mpv.Core.WinUI;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Helpers;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Core;

/// <summary>
/// MPV 播放器视图模型.
/// </summary>
internal sealed partial class MpvPlayerViewModel(
    ISettingsService settingsService,
    IWindowService windowService,
    INotificationService notificationService,
    IStatisticsService statisticsService,
    ISmtcService smtcService,
    IPathService pathService,
    ILogger<MpvPlayerViewModel> logger,
    DispatcherQueue dispatcherQueue
)
    : PlayerViewModelBase(
        settingsService,
        windowService,
        notificationService,
        statisticsService,
        smtcService,
        logger,
        dispatcherQueue
    )
{
    private static bool _isLibraryInitialized;
    private static readonly Lock _libraryInitLock = new();

    private readonly IPathService _pathService = pathService;

    private readonly SemaphoreSlim _clientLock = new(1, 1);
    private MpvIslandPlayer? _playerControl;
    private MpvClient? _client;
    private nint _hostWindowHandle;
    private bool _isDisposed;
    private bool _hasLoadedCurrentMedia;
    private volatile bool _isMediaReady;
    private int _hasEnded;
    private int _sourceGeneration;
    private long _mediaLoadedTick;
    private int _lastReportedIntPosition = -1;

    /// <summary>
    /// CENC 解密密钥.
    /// </summary>
    public override string? DecryptionKey { get; set; }

    /// <summary>
    /// 宿主子窗口是否可见（用于浮层隐藏复用）.
    /// </summary>
    [ObservableProperty]
    public partial bool IsHostVisible { get; set; } = true;

    /// <summary>
    /// 控制宿主子窗口显示或隐藏.
    /// </summary>
    public void SetHostVisible(bool isVisible) => IsHostVisible = isVisible;

    /// <summary>
    /// 初始化 MPV 播放器宿主关联.
    /// </summary>
    public async Task InitializeAsync(MpvIslandPlayer control, nint hostWindowHandle)
    {
        if (_isInitialized && _playerControl == control && _hostWindowHandle == hostWindowHandle)
        {
            return;
        }

        _playerControl = control;
        _hostWindowHandle = hostWindowHandle;
        _isDisposed = false;
        IsPlayerInitializing = false;
        _isInitialized = true;
        RaiseInitializedEvent();
        await TryLoadPlayDataAsync();
    }

    /// <inheritdoc/>
    protected override bool IsMediaLoaded() =>
        !_isDisposed && _client is { IsDisposed: false } && _hasLoadedCurrentMedia;

    /// <inheritdoc/>
    protected override async Task OnLoadPlayDataAsync()
    {
        string? mediaUrl = !string.IsNullOrEmpty(_videoUrl) ? _videoUrl : _audioUrl;
        if (string.IsNullOrEmpty(mediaUrl) || _hostWindowHandle == 0 || _isClosed)
        {
            return;
        }

        CommunityToolkit
            .Mvvm.DependencyInjection.Ioc.Default.GetService<Contracts.Services.IAudiobookPlaybackService>()
            ?.PauseIfPlaying();

        int generation = Interlocked.Increment(ref _sourceGeneration);
        _isDisposed = false;
        Volatile.Write(ref _hasEnded, 0);
        Volatile.Write(ref _mediaLoadedTick, 0);
        _lastReportedIntPosition = -1;
        _isMediaReady = false;
        UpdateState(PlayerState.Opening);

        bool isLocal = IsLocalSource(mediaUrl);
        string sourceSummary = GetSafeSourceSummary(mediaUrl);
        bool hasKey = !isLocal && !string.IsNullOrEmpty(DecryptionKey);
        MpvPlayOptions playOptions = new()
        {
            WindowHandle = _hostWindowHandle,
            StartPosition = Position > 0 ? Position : null,
            InitialVolume = Volume,
            InitialSpeed = Speed > 0 ? Speed : _settings.PlayerSpeed,
            StartPaused = !_autoPlay,
            EnableYtdl = false,
            EnableCookies = !isLocal,
            Referer = isLocal ? null : CustomReferer,
            DecryptionKey = !isLocal ? DecryptionKey : null,
        };

        // 快路径：客户端已就绪且锁未被占用时同步切集（不让渡 UI 线程，避免切集瞬间弹出 LoadingWidget）
        if (_client is { IsDisposed: false } existingClient && _clientLock.Wait(0))
        {
            try
            {
                if (_isClosed || generation != Volatile.Read(ref _sourceGeneration))
                {
                    return;
                }

                _logger.ZLogInformation(
                    $"开始播放 gen={generation} mode=fast title={Title} local={isLocal} hasKey={hasKey} startPos={Position}s autoPlay={_autoPlay} source={sourceSummary}"
                );
                existingClient.PlayFast(mediaUrl, playOptions);
                _hasLoadedCurrentMedia = true;
                return;
            }
            catch (Exception ex)
            {
                _hasLoadedCurrentMedia = false;
                _isMediaReady = false;
                _logger.ZLogError(
                    ex,
                    $"快速加载媒体失败 gen={generation} title={Title} local={isLocal} hasKey={hasKey} source={sourceSummary}"
                );
                UpdateState(PlayerState.Failed);
                return;
            }
            finally
            {
                _clientLock.Release();
            }
        }

        await _clientLock.WaitAsync();
        try
        {
            if (_isClosed || generation != Volatile.Read(ref _sourceGeneration))
            {
                return;
            }

            MpvClient client = await EnsureClientAsync();
            if (_isClosed || generation != Volatile.Read(ref _sourceGeneration))
            {
                return;
            }

            _logger.ZLogInformation(
                $"开始播放 gen={generation} mode=normal title={Title} local={isLocal} hasKey={hasKey} startPos={Position}s autoPlay={_autoPlay} source={sourceSummary}"
            );
            await client.PlayAsync(mediaUrl, playOptions);
            _hasLoadedCurrentMedia = true;
        }
        catch (Exception ex)
        {
            _hasLoadedCurrentMedia = false;
            _isMediaReady = false;
            _logger.ZLogError(
                ex,
                $"加载媒体失败 gen={generation} title={Title} local={isLocal} hasKey={hasKey} source={sourceSummary}"
            );
            UpdateState(PlayerState.Failed);
        }
        finally
        {
            _clientLock.Release();
        }
    }

    /// <inheritdoc/>
    public override void ReleaseCurrentSource(bool clearSource = true)
    {
        Interlocked.Increment(ref _sourceGeneration);
        _isMediaReady = false;
        Volatile.Write(ref _hasEnded, 0);
        Volatile.Write(ref _mediaLoadedTick, 0);
        _lastReportedIntPosition = -1;
        if (clearSource)
        {
            _hasLoadedCurrentMedia = false;
            if (_client is { IsDisposed: false } client)
            {
                client.StopFast();
            }
        }
    }

    /// <inheritdoc/>
    protected override async Task OnCloseAsync()
    {
        Interlocked.Increment(ref _sourceGeneration);
        _isDisposed = true;
        _hasLoadedCurrentMedia = false;
        _isMediaReady = false;
        Volatile.Write(ref _hasEnded, 0);
        Volatile.Write(ref _mediaLoadedTick, 0);
        _lastReportedIntPosition = -1;

        await _clientLock.WaitAsync();
        try
        {
            await DisposeClientAsync();
        }
        finally
        {
            _clientLock.Release();
        }
    }

    /// <inheritdoc/>
    protected override async Task OnPauseAsync()
    {
        if (_client is { IsDisposed: false } client)
        {
            try
            {
                await client.PauseAsync();
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"MPV 暂停失败.");
            }
        }
    }

    /// <inheritdoc/>
    protected override async Task OnTogglePlayPauseAsync()
    {
        if (!IsMediaLoaded() || _client is null)
        {
            return;
        }

        try
        {
            if (!IsPaused)
            {
                await _client.PauseAsync();
                return;
            }

            if (
                Volatile.Read(ref _hasEnded) != 0
                || (Duration > 0 && Math.Abs(Position - Duration) <= 1)
            )
            {
                Volatile.Write(ref _hasEnded, 0);
                await _client.SetCurrentPositionAsync(0);
            }

            await _client.ResumeAsync();
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"MPV 切换播放/暂停失败.");
        }
    }

    /// <inheritdoc/>
    protected override async Task ForcePlayAsync()
    {
        if (IsMediaLoaded() && _client is not null)
        {
            await _client.ResumeAsync();
        }
    }

    /// <inheritdoc/>
    protected override async Task OnSeekAsync(TimeSpan position)
    {
        if (_client is not { IsDisposed: false } client)
        {
            return;
        }

        Volatile.Write(ref _hasEnded, 0);
        await client.SetCurrentPositionAsync(position.TotalSeconds);
    }

    /// <inheritdoc/>
    protected override void OnSetVolume(int value)
    {
        if (_client is { IsDisposed: false } client)
        {
            _ = SetVolumeSafeAsync(client, value);
        }
    }

    /// <inheritdoc/>
    protected override void OnSetSpeed(double speed)
    {
        if (_client is { IsDisposed: false } client)
        {
            _ = SetSpeedSafeAsync(client, speed);
        }

        _speedAction?.Invoke(speed);
    }

    /// <inheritdoc/>
    protected override async Task OnTakeScreenshotAsync(string path)
    {
        if (_client is { IsDisposed: false } client)
        {
            await client.TakeScreenshotAsync(path);
        }
    }

    private async Task<MpvClient> EnsureClientAsync()
    {
        if (_client is { IsDisposed: false })
        {
            return _client;
        }

        EnsureLibraryInitialized();
        MpvClient client = await MpvClient.CreateAsync(
            new MpvInitializeOptions { UseConfig = false, LoadScripts = false },
            _logger
        );

        await ApplyClientSettingsAsync(client);

        client.DataNotify += OnClientDataNotify;
        client.ReachFileLoading += OnClientReachFileLoading;
        client.ReachFileLoaded += OnClientReachFileLoaded;
        client.ReachFileEnd += OnClientReachFileEnd;
        client.FileFailed += OnClientFileFailed;

        _client = client;
        return client;
    }

    private async Task ApplyClientSettingsAsync(MpvClient client)
    {
        if (_settings.MpvDecodeMode == MpvDecodeMode.Custom)
        {
            string configPath = MpvConfigHelper.EnsureConfigFile(_pathService.SettingsFolderPath);
            await client.SetConfigFileAsync(configPath);
        }
        else
        {
            VideoOutputType vo = _settings.MpvVideoOutput switch
            {
                MpvVideoOutputMode.GpuNext => VideoOutputType.GpuNext,
                _ => VideoOutputType.Gpu,
            };
            await client.SetVideoOutputAsync(vo);

            (GpuApiType gpuApi, GpuContextType gpuContext, HardwareDecodeType hwdec) =
                _settings.MpvDecodeMode switch
                {
                    MpvDecodeMode.Nvdec => (
                        GpuApiType.Vulkan,
                        GpuContextType.WindowsVulkan,
                        HardwareDecodeType.Nvdec
                    ),
                    MpvDecodeMode.Vulkan => (
                        GpuApiType.Vulkan,
                        GpuContextType.WindowsVulkan,
                        HardwareDecodeType.Vulkan
                    ),
                    MpvDecodeMode.Software => (
                        GpuApiType.D3D11,
                        GpuContextType.D3D11,
                        HardwareDecodeType.None
                    ),
                    _ => (GpuApiType.D3D11, GpuContextType.D3D11, HardwareDecodeType.D3D11va),
                };

            await client.SetGpuApiAsync(gpuApi);
            await client.SetGpuContextAsync(gpuContext);
            await client.SetHardwareDecodeAsync(hwdec);

            if (_settings.MpvProfile == MpvProfileMode.Fast)
            {
                await client.SetBuiltInProfileAsync("fast");
            }
            else if (_settings.MpvProfile == MpvProfileMode.HighQuality)
            {
                await client.SetBuiltInProfileAsync("high-quality");
            }

            string hrSeek = _settings.MpvHrSeek switch
            {
                MpvHrSeekMode.Yes => "yes",
                MpvHrSeekMode.No => "no",
                MpvHrSeekMode.Absolute => "absolute",
                _ => "default",
            };
            await client.SetHrSeekAsync(hrSeek);

            int maxCacheMiB = Math.Clamp(_settings.MpvMaxCacheMiB, 1, 2048);
            int maxBackCacheMiB = Math.Clamp(_settings.MpvMaxBackCacheMiB, 0, 1024);
            int maxCacheSecs = Math.Clamp(_settings.MpvMaxCacheSeconds, 1, 1200);
            await client.SetDemuxerMaxBytesAsync($"{maxCacheMiB}MiB");
            await client.SetDemuxerMaxBackBytesAsync($"{maxBackCacheMiB}MiB");
            await client.SetDemuxerReadaheadSecondsAsync(maxCacheSecs);
            await client.SetAudioExclusiveAsync(_settings.MpvAudioExclusive);
        }

        MpvLogLevel logLevel = _settings.MpvLogVerbosity switch
        {
            MpvLogVerbosity.None => MpvLogLevel.None,
            MpvLogVerbosity.Fatal => MpvLogLevel.Fatal,
            MpvLogVerbosity.Error => MpvLogLevel.Error,
            MpvLogVerbosity.Info => MpvLogLevel.Info,
            MpvLogVerbosity.V => MpvLogLevel.V,
            MpvLogVerbosity.Debug => MpvLogLevel.Debug,
            _ => MpvLogLevel.Warn,
        };
        await client.SetLogLevelAsync(logLevel);
        await client.UseIdleAsync(true);
        await client.UseKeepOpenAsync(true, always: true);
        await client.SetTlsVerifyAsync(false);
        await client.SetNetworkTimeoutAsync(10);
        await client.SetAutoCreatePlaylistAsync(false);
        await client.SetScreenshotFormatAsync(ScreenshotFormat.Png);

        _logger.ZLogInformation(
            $"配置已应用 decodeMode={_settings.MpvDecodeMode} vo={_settings.MpvVideoOutput} profile={_settings.MpvProfile} hrSeek={_settings.MpvHrSeek} logLevel={logLevel}"
        );
    }

    private async Task DisposeClientAsync()
    {
        if (_client is null)
        {
            return;
        }

        MpvClient client = _client;
        _client = null;

        client.DataNotify -= OnClientDataNotify;
        client.ReachFileLoading -= OnClientReachFileLoading;
        client.ReachFileLoaded -= OnClientReachFileLoaded;
        client.ReachFileEnd -= OnClientReachFileEnd;
        client.FileFailed -= OnClientFileFailed;

        try
        {
            await client.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"释放 MpvClient 失败.");
        }
    }

    private void OnClientReachFileLoading(object? sender, EventArgs e)
    {
        if (_isDisposed || sender != _client)
        {
            return;
        }

        UpdateState(PlayerState.Opening);
    }

    private async void OnClientReachFileLoaded(object? sender, EventArgs e)
    {
        if (_isDisposed || sender is not MpvClient client || client != _client)
        {
            return;
        }

        int loadedGeneration = Volatile.Read(ref _sourceGeneration);
        _isMediaReady = true;
        Volatile.Write(ref _hasEnded, 0);
        Volatile.Write(ref _mediaLoadedTick, Environment.TickCount64);

        try
        {
            double duration = await client.GetDurationAsync();
            if (_isDisposed || loadedGeneration != Volatile.Read(ref _sourceGeneration))
            {
                return;
            }

            if (duration > 0)
            {
                UpdatePosition(Position, Convert.ToInt32(duration));
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"文件加载完成后获取时长失败 gen={loadedGeneration}");
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (_isDisposed || loadedGeneration != Volatile.Read(ref _sourceGeneration))
            {
                return;
            }

            _speedAction?.Invoke(Speed > 0 ? Speed : 1.0);
            _mediaOpenedAction?.Invoke();
            if (_autoPlay)
            {
                UpdateState(PlayerState.Playing);
            }
            else
            {
                UpdateState(PlayerState.Paused);
            }
        });
    }

    private void OnClientReachFileEnd(object? sender, EventArgs e)
    {
        if (sender != _client)
        {
            return;
        }

        HandleFileEnd(fromStateChange: false);
    }

    private void HandleFileEnd(bool fromStateChange)
    {
        if (_isDisposed || !_isMediaReady)
        {
            return;
        }

        if (fromStateChange)
        {
            long loadedTick = Volatile.Read(ref _mediaLoadedTick);
            if (
                loadedTick > 0
                && Environment.TickCount64 - loadedTick < 1000
                && Duration > 3
                && Position < Duration - 2
            )
            {
                _logger.ZLogWarning(
                    $"忽略切集后立即到达的异常 EOF 状态 (Position={Position}, Duration={Duration})."
                );
                return;
            }
        }

        if (Interlocked.CompareExchange(ref _hasEnded, 1, 0) != 0)
        {
            return;
        }

        int endedGeneration = Volatile.Read(ref _sourceGeneration);
        long loadedTickAtEnd = Volatile.Read(ref _mediaLoadedTick);
        long elapsedMs = loadedTickAtEnd > 0 ? Environment.TickCount64 - loadedTickAtEnd : -1;
        _logger.ZLogInformation(
            $"触发播放结束 fromStateChange={fromStateChange} gen={endedGeneration} title={Title} pos={Position}/{Duration} elapsedMs={elapsedMs}"
        );
        _dispatcherQueue.TryEnqueue(() =>
        {
            if (
                _isDisposed
                || endedGeneration != Volatile.Read(ref _sourceGeneration)
                || !_isMediaReady
            )
            {
                return;
            }

            if (Duration > 0)
            {
                UpdatePosition(Duration, Duration);
            }

            ReachEnd();
        });
    }

    private void OnClientFileFailed(object? sender, Mpv.Core.Interop.MpvError error)
    {
        if (_isDisposed || sender != _client)
        {
            return;
        }

        _isMediaReady = false;
        string sourceSummary = GetSafeSourceSummary(
            !string.IsNullOrEmpty(_videoUrl) ? _videoUrl : _audioUrl
        );
        _logger.ZLogError(
            $"播放文件失败 error={error} gen={Volatile.Read(ref _sourceGeneration)} title={Title} pos={Position}/{Duration} hasKey={!string.IsNullOrEmpty(DecryptionKey)} source={sourceSummary}"
        );
        UpdateState(PlayerState.Failed);
    }

    private void OnClientDataNotify(object? sender, MpvClientNotifyEventArgs e)
    {
        if (_isDisposed || sender != _client)
        {
            return;
        }

        switch (e.Id)
        {
            case MpvClientEventId.PositionChanged when e.Data is double posSeconds:
            {
                int pos = Convert.ToInt32(Math.Max(0, posSeconds));
                if (pos != _lastReportedIntPosition)
                {
                    _lastReportedIntPosition = pos;
                    UpdatePosition(pos, null);
                }
                break;
            }
            case MpvClientEventId.DurationChanged when e.Data is double durSeconds:
            {
                if (durSeconds > 0)
                {
                    UpdatePosition(Position, Convert.ToInt32(durSeconds));
                }
                break;
            }
            case MpvClientEventId.StateChanged when e.Data is MpvPlayerState mpvState:
            {
                HandleMpvStateChanged(mpvState);
                break;
            }
            case MpvClientEventId.SpeedChanged when e.Data is double speed:
            {
                _dispatcherQueue.TryEnqueue(() => _speedAction?.Invoke(speed));
                break;
            }
        }
    }

    private void HandleMpvStateChanged(MpvPlayerState mpvState)
    {
        if (!_isMediaReady && mpvState is MpvPlayerState.Idle or MpvPlayerState.End)
        {
            return;
        }

        if (mpvState == MpvPlayerState.End)
        {
            HandleFileEnd(fromStateChange: true);
            return;
        }

        PlayerState mapped = mpvState switch
        {
            MpvPlayerState.Playing => PlayerState.Playing,
            MpvPlayerState.Paused => PlayerState.Paused,
            MpvPlayerState.Buffering or MpvPlayerState.Seeking => PlayerState.Buffering,
            _ => PlayerState.None,
        };
        UpdateState(mapped);
    }

    private async Task SetVolumeSafeAsync(MpvClient client, int value)
    {
        try
        {
            await client.SetVolumeAsync(value);
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"MPV 设置音量失败.");
        }
    }

    private async Task SetSpeedSafeAsync(MpvClient client, double speed)
    {
        try
        {
            await client.SetSpeedAsync(Math.Clamp(speed, 0.01, 100));
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"MPV 设置倍速失败.");
        }
    }

    private static bool IsLocalSource(string source) =>
        (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && uri.IsFile)
        || Path.IsPathRooted(source);

    private static string GetSafeSourceSummary(string? source)
    {
        if (string.IsNullOrEmpty(source))
        {
            return "<empty>";
        }

        if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri))
        {
            if (uri.IsFile)
            {
                return $"file:{Path.GetFileName(uri.LocalPath)}";
            }

            return $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}";
        }

        return Path.IsPathRooted(source) ? $"file:{Path.GetFileName(source)}" : "<unknown>";
    }

    private void EnsureLibraryInitialized()
    {
        if (_isLibraryInitialized)
        {
            return;
        }

        lock (_libraryInitLock)
        {
            if (_isLibraryInitialized)
            {
                return;
            }

            MpvIslandHost.SetLogger(_logger);
            string arch = RuntimeInformation.ProcessArchitecture switch
            {
                Architecture.Arm64 => "arm64",
                Architecture.X86 => "x86",
                _ => "x64",
            };
            string dllPath = Path.Combine(
                AppContext.BaseDirectory,
                "Assets",
                "Player",
                arch,
                "libmpv-2.dll"
            );
            string resolvedPath = File.Exists(dllPath) ? dllPath : "libmpv-2.dll";
            MpvClient.InitializeLibrary(resolvedPath);
            _logger.ZLogInformation($"动态库初始化 path={resolvedPath}");
            _isLibraryInitialized = true;
        }
    }
}
