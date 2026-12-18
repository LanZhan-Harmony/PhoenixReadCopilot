/*using System.Diagnostics.CodeAnalysis;
using System.Text;
using FFmpegInteropX;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Strings;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.Streams;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.Core;

/// <summary>
/// FFmpeg 播放器视图模型.
/// </summary>
internal sealed partial class FFmpegPlayerViewModel(
    ISettingsService settingsService,
    IWindowService windowService,
    INotificationService notificationService,
    IStatisticsService statisticsService,
    ISmtcService smtcService,
    ILogger<FFmpegPlayerViewModel> logger,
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
    private MediaPlayerElement? _element;
    private FFmpegMediaSource? _ffmpegSource;
    private IRandomAccessStream? _localStream;
    private MediaPlaybackItem? _activePlaybackItem;
    private FFmpegMediaSource? _preloadedSource;
    private IRandomAccessStream? _preloadedLocalStream;
    private string? _preloadedUrl;
    private readonly SemaphoreSlim _preloadLock = new(1, 1);
    private int _sourceGeneration;
    private bool _isDisposed;
    private bool _hasEnded;
    private bool _pendingAutoPlayAfterOpen;

    /// <summary>
    /// 后台预加载下一集 FFmpeg 媒体源 (提前进行网络探测与解密初始化，或预打开本地文件流，实现 0 秒无缝秒切).
    /// </summary>
    public async Task PreloadSourceAsync(string videoUrl, string? decryptionKey, string? referer)
    {
        if (
            _isDisposed
            || string.IsNullOrEmpty(videoUrl)
            || videoUrl == _preloadedUrl
            || videoUrl == _videoUrl
        )
        {
            return;
        }

        await _preloadLock.WaitAsync();
        try
        {
            if (_isDisposed || videoUrl == _preloadedUrl)
            {
                return;
            }

            DisposePreloadedSource();

            if (TryGetLocalFilePath(videoUrl, out string localPath))
            {
                StorageFile file = await StorageFile.GetFileFromPathAsync(localPath);
                IRandomAccessStream stream = await file.OpenReadAsync();
                try
                {
                    FFmpegMediaSource source = await FFmpegMediaSource.CreateFromStreamAsync(
                        stream,
                        CreateLocalMediaSourceConfig()
                    );
                    if (_isDisposed)
                    {
                        source.Dispose();
                        stream.Dispose();
                        return;
                    }

                    _preloadedLocalStream = stream;
                    _preloadedSource = source;
                    _preloadedUrl = videoUrl;
                }
                catch
                {
                    stream.Dispose();
                    throw;
                }
            }
            else
            {
                MediaSourceConfig config = CreateMediaSourceConfig(decryptionKey, referer);
                FFmpegMediaSource source = await FFmpegMediaSource.CreateFromUriAsync(
                    videoUrl,
                    config
                );
                if (_isDisposed)
                {
                    source.Dispose();
                    return;
                }

                _preloadedSource = source;
                _preloadedUrl = videoUrl;
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"预加载下一集 FFmpegMediaSource 失败.");
            DisposePreloadedSource();
        }
        finally
        {
            _preloadLock.Release();
        }
    }

    /// <summary>
    /// 检查指定媒体地址是否已完成预载且尚未消费.
    /// </summary>
    public bool HasPreloadedUrl(string videoUrl)
    {
        if (string.IsNullOrEmpty(videoUrl) || !_preloadLock.Wait(0))
        {
            return false;
        }

        try
        {
            return _preloadedSource is not null && _preloadedUrl == videoUrl;
        }
        finally
        {
            _preloadLock.Release();
        }
    }

    /// <summary>
    /// 检查并消费已预载的媒体源.
    /// </summary>
    public bool TryConsumePreloadedSource(
        string videoUrl,
        [NotNullWhen(true)] out FFmpegMediaSource? source,
        out IRandomAccessStream? localStream
    )
    {
        _preloadLock.Wait();
        try
        {
            if (_preloadedSource is not null && _preloadedUrl == videoUrl)
            {
                source = _preloadedSource;
                localStream = _preloadedLocalStream;
                _preloadedSource = null;
                _preloadedLocalStream = null;
                _preloadedUrl = null;
                return true;
            }

            source = null;
            localStream = null;
            return false;
        }
        finally
        {
            _preloadLock.Release();
        }
    }

    /// <summary>
    /// 释放预载的媒体源.
    /// </summary>
    public void DisposePreloadedSource()
    {
        if (_preloadedSource is not null)
        {
            try
            {
                _preloadedSource.PlaybackSession = null;
                _preloadedSource.Dispose();
            }
            catch { }
            _preloadedSource = null;
        }

        if (_preloadedLocalStream is not null)
        {
            try
            {
                _preloadedLocalStream.Dispose();
            }
            catch { }
            _preloadedLocalStream = null;
        }

        _preloadedUrl = null;
    }

    /// <summary>
    /// CENC 解密密钥.
    /// </summary>
    public override string? DecryptionKey { get; set; }

    /// <summary>
    /// 媒体播放器.
    /// </summary>
    public MediaPlayer? Player { get; private set; }

    /// <summary>
    /// 初始化.
    /// </summary>
    /// <returns><see cref="Task"/>.</returns>
    public async Task InitializeAsync(MediaPlayerElement element)
    {
        _element = element;
        IsPlayerInitializing = true;
        if (Player is not null)
        {
            await CloseAsync();
        }

        IsPlayerInitializing = false;
        _isInitialized = true;
        RaiseInitializedEvent();
        await TryLoadPlayDataAsync();
    }

    private MediaPlayer CreatePlayer()
    {
        _isDisposed = false;
        MediaPlayer player = new();
        player.CommandManager.IsEnabled = false;
        player.MediaOpened += OnMediaPlayerOpened;
        player.CurrentStateChanged += OnMediaPlayerStateChanged;
        player.MediaFailed += OnMediaPlayerFailed;
        player.MediaEnded += OnMediaPlayerEnded;
        player.Volume = _settings.PlayerVolume / 100.0;

        return player;
    }

    private void OnMediaPlayerFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
    {
        if (
            args.ExtendedErrorCode?.HResult == -1072873851
            || args.Error == MediaPlayerError.Unknown
        )
        {
            // 不处理 Shutdown 造成的错误.
            return;
        }

        int failedGeneration = Volatile.Read(ref _sourceGeneration);
        MediaPlaybackItem? activeItem = _activePlaybackItem;
        if (activeItem is null)
        {
            // 旧源已主动释放（如切集），忽略延迟到达的失败事件.
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (
                _isDisposed
                || Player is null
                || sender != Player
                || failedGeneration != Volatile.Read(ref _sourceGeneration)
                || !ReferenceEquals(Player.Source, activeItem)
                || !IsMediaLoaded()
            )
            {
                return;
            }

            string message = string.Empty;
            switch (args.Error)
            {
                case MediaPlayerError.Aborted:
                    message = Resources.Aborted;
                    break;
                case MediaPlayerError.NetworkError:
                    message = Resources.NetworkError;
                    break;
                case MediaPlayerError.DecodingError:
                    message = Resources.DecodingError;
                    break;
                case MediaPlayerError.SourceNotSupported:
                    message = Resources.SourceNotSupported;
                    break;
                default:
                    break;
            }

            _pendingAutoPlayAfterOpen = false;
            UpdateState(PlayerState.Failed);
            _logger.ZLogError(
                $"播放失败: {args.Error} | {args.ErrorMessage} | 0x{args.ExtendedErrorCode?.HResult:X8}"
            );
        });
    }

    private void OnMediaPlayerEnded(MediaPlayer sender, object args)
    {
        int endedGeneration = Volatile.Read(ref _sourceGeneration);
        MediaPlaybackItem? activeItem = _activePlaybackItem;
        if (activeItem is null)
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(() =>
        {
            if (
                _isDisposed
                || Player is null
                || sender != Player
                || endedGeneration != Volatile.Read(ref _sourceGeneration)
                || !ReferenceEquals(Player.Source, activeItem)
                || !IsMediaLoaded()
                || _hasEnded
            )
            {
                return;
            }

            try
            {
                sender.Pause();
            }
            catch { }

            _hasEnded = true;
            ReachEnd();
        });
    }

    private void OnMediaPlayerStateChanged(MediaPlayer sender, object args)
    {
        _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () =>
        {
            if (_isDisposed || Player is null)
            {
                return;
            }

            PlayerState state = PlayerState.None;
            try
            {
                MediaPlaybackSession? session = sender.PlaybackSession;
                if (session is null)
                {
                    return;
                }

                state = session.PlaybackState switch
                {
                    MediaPlaybackState.Opening => PlayerState.Opening,
                    MediaPlaybackState.Buffering => PlayerState.Buffering,
                    MediaPlaybackState.Playing => PlayerState.Playing,
                    MediaPlaybackState.Paused => PlayerState.Paused,
                    _ => PlayerState.None,
                };
            }
            catch
            {
                return;
            }

            UpdateState(state);
        });
    }

    private void OnMediaPlayerOpened(MediaPlayer sender, object args)
    {
        int openedGeneration = Volatile.Read(ref _sourceGeneration);
        MediaPlaybackItem? activeItem = _activePlaybackItem;

        _dispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () =>
        {
            if (
                _isDisposed
                || Player is null
                || sender != Player
                || openedGeneration != Volatile.Read(ref _sourceGeneration)
                || (activeItem is not null && !ReferenceEquals(Player.Source, activeItem))
            )
            {
                return;
            }

            _hasEnded = false;
            MediaPlaybackSession? session = null;
            try
            {
                session = sender.PlaybackSession;
            }
            catch
            {
                return;
            }

            if (session is null)
            {
                return;
            }

            try
            {
                _ffmpegSource?.PlaybackSession = session;
            }
            catch { }

            try
            {
                session.PlaybackRate = _settings.PlayerSpeed;
                _speedAction?.Invoke(session.PlaybackRate);
            }
            catch { }

            double duration = 0;
            try
            {
                if (session.PlaybackState != MediaPlaybackState.None)
                {
                    duration = session.NaturalDuration.TotalSeconds;
                }
            }
            catch
            {
                // 忽略底层 COMException
            }
            if (duration <= 0 && _ffmpegSource?.Duration.TotalSeconds > 0)
            {
                duration = _ffmpegSource.Duration.TotalSeconds;
            }

            if (duration > 0)
            {
                UpdatePosition(Position, Convert.ToInt32(duration));
            }

            if (Position > 0)
            {
                try
                {
                    session.Position = TimeSpan.FromSeconds(Position);
                }
                catch { }
            }

            try
            {
                session.PositionChanged -= OnMediaPositionChanged;
                session.PositionChanged += OnMediaPositionChanged;
                session.NaturalDurationChanged -= OnMediaNaturalDurationChanged;
                session.NaturalDurationChanged += OnMediaNaturalDurationChanged;
            }
            catch { }

            // 先清透切集冻结帧，再开始推进播放，确保 2 倍速等场景也不会漏掉开头画面
            _mediaOpenedAction?.Invoke();

            if (_pendingAutoPlayAfterOpen)
            {
                _pendingAutoPlayAfterOpen = false;
                try
                {
                    Player.Play();
                }
                catch { }
            }
        });
    }

    private void OnMediaNaturalDurationChanged(MediaPlaybackSession sender, object args)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (_isDisposed || Player is null)
                {
                    return;
                }

                double duration = 0;
                try
                {
                    if (sender.PlaybackState == MediaPlaybackState.None)
                    {
                        return;
                    }

                    duration = sender.NaturalDuration.TotalSeconds;
                }
                catch
                {
                    return;
                }
                if (duration <= 0 && _ffmpegSource?.Duration.TotalSeconds > 0)
                {
                    duration = _ffmpegSource.Duration.TotalSeconds;
                }

                if (duration > 0)
                {
                    UpdatePosition(Position, Convert.ToInt32(duration));
                }
            }
            catch { }
        });
    }

    private void OnMediaPositionChanged(MediaPlaybackSession sender, object args)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            try
            {
                if (_isDisposed || Player is null)
                {
                    return;
                }

                double duration = 0;
                double position = 0;
                try
                {
                    if (sender.PlaybackState == MediaPlaybackState.None)
                    {
                        return;
                    }

                    duration = sender.NaturalDuration.TotalSeconds;
                    position = sender.Position.TotalSeconds;
                }
                catch
                {
                    return;
                }
                if (duration <= 0 && _ffmpegSource?.Duration.TotalSeconds > 0)
                {
                    duration = _ffmpegSource.Duration.TotalSeconds;
                }

                if (duration <= 0 && Duration > 0)
                {
                    duration = Duration;
                }

                if (duration > 0 && position >= duration)
                {
                    if (!_hasEnded)
                    {
                        try
                        {
                            Player?.Pause();
                        }
                        catch { }

                        _hasEnded = true;
                        UpdatePosition(Convert.ToInt32(duration), Convert.ToInt32(duration));
                        ReachEnd();
                    }
                    return;
                }

                UpdatePosition(
                    Convert.ToInt32(position),
                    duration > 0 ? Convert.ToInt32(duration) : 0
                );
            }
            catch { }
        });
    }

    /// <inheritdoc/>
    protected override Task OnCloseAsync()
    {
        DisposePreloadedSource();

        if (Player is null && _ffmpegSource is null)
        {
            return Task.CompletedTask;
        }

        _isDisposed = true;
        _element?.SetMediaPlayer(null);

        if (Player is not null)
        {
            try
            {
                Player.Pause();
            }
            catch { }

            try
            {
                if (Player.PlaybackSession is not null)
                {
                    Player.PlaybackSession.PositionChanged -= OnMediaPositionChanged;
                    Player.PlaybackSession.NaturalDurationChanged -= OnMediaNaturalDurationChanged;
                }
            }
            catch { }

            try
            {
                Player.MediaOpened -= OnMediaPlayerOpened;
                Player.CurrentStateChanged -= OnMediaPlayerStateChanged;
                Player.MediaFailed -= OnMediaPlayerFailed;
                Player.MediaEnded -= OnMediaPlayerEnded;
                Player.Source = null;
                Player.Dispose();
            }
            catch { }
            Player = null;
        }

        if (_ffmpegSource is not null)
        {
            try
            {
                _ffmpegSource.PlaybackSession = null;
                _ffmpegSource.Dispose();
            }
            catch { }
            _ffmpegSource = null;
        }

        GC.Collect(1, GCCollectionMode.Optimized);
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override bool IsMediaLoaded() =>
        !_isDisposed && Player is not null && _ffmpegSource is not null;

    /// <inheritdoc/>
    protected override Task OnPauseAsync()
    {
        if (Player is not null)
        {
            try
            {
                Player.Pause();
            }
            catch { }
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task OnTogglePlayPauseAsync()
    {
        if (!IsMediaLoaded() || Player?.PlaybackSession is null)
        {
            return Task.CompletedTask;
        }

        if (Player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
        {
            Player.Pause();
        }
        else
        {
            if (_hasEnded || (Duration > 0 && Math.Abs(Position - Duration) <= 1))
            {
                _hasEnded = false;
                Player.Position = TimeSpan.Zero;
            }
            Player.Play();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task ForcePlayAsync()
    {
        if (IsMediaLoaded())
        {
            Player?.Play();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task OnSeekAsync(TimeSpan position)
    {
        if (Player is null)
        {
            return Task.CompletedTask;
        }

        try
        {
            if (Player.PlaybackSession?.CanSeek == false && !Player.CanSeek)
            {
                _notificationService.ShowInAppNotification(
                    Resources.CanNotSeek,
                    NotificationType.Warning
                );
                return Task.CompletedTask;
            }

            _hasEnded = false;
            Player.Position = position;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"执行 Seek 失败.");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override void OnSetVolume(int value)
    {
        Player?.Volume = value / 100.0;
    }

    /// <inheritdoc/>
    protected override void OnSetSpeed(double speed)
    {
        if (Player is null)
        {
            return;
        }

        Player.PlaybackRate = speed;
        _speedAction?.Invoke(speed);
    }

    /// <inheritdoc/>
    protected override async Task OnTakeScreenshotAsync(string path)
    {
        if (Player?.PlaybackSession is null)
        {
            return;
        }

        CanvasRenderTarget renderTarget = new(
            CanvasDevice.GetSharedDevice(),
            Player.PlaybackSession.NaturalVideoWidth,
            Player.PlaybackSession.NaturalVideoHeight,
            96
        );
        Player.CopyFrameToVideoSurface(renderTarget);
        await renderTarget.SaveAsync(path, CanvasBitmapFileFormat.Png);
    }

    /// <summary>
    /// 捕获当前视频帧的像素数据 (BGRA8)，用于切集平滑无缝过渡.
    /// </summary>
    public byte[]? CaptureCurrentFrame(out int width, out int height)
    {
        width = 0;
        height = 0;

        if (Player?.PlaybackSession is null)
        {
            return null;
        }

        try
        {
            int vidWidth = (int)Player.PlaybackSession.NaturalVideoWidth;
            int vidHeight = (int)Player.PlaybackSession.NaturalVideoHeight;

            if (vidWidth <= 0 || vidHeight <= 0)
            {
                return null;
            }

            width = vidWidth;
            height = vidHeight;

            using CanvasRenderTarget renderTarget = new(
                CanvasDevice.GetSharedDevice(),
                vidWidth,
                vidHeight,
                96
            );
            Player.CopyFrameToVideoSurface(renderTarget);
            return renderTarget.GetPixelBytes();
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"捕获切集视频帧失败.");
            return null;
        }
    }

    /// <inheritdoc/>
    protected override async Task OnLoadPlayDataAsync()
    {
        // 1. 无缝秒切：若命中预载源且已有 Player，直接替换 Player.Source，不销毁 Player、不解绑 Element，0 延迟无缝瞬播
        if (
            Player is not null
            && !string.IsNullOrEmpty(_videoUrl)
            && TryConsumePreloadedSource(
                _videoUrl,
                out FFmpegMediaSource? preloaded,
                out IRandomAccessStream? preloadedLocalStream
            )
        )
        {
            FFmpegMediaSource? oldSource = _ffmpegSource;
            IRandomAccessStream? oldStream = _localStream;
            try
            {
                _ffmpegSource = preloaded;
                _localStream = preloadedLocalStream;
                if (_ffmpegSource.Duration > TimeSpan.Zero)
                {
                    Duration = Convert.ToInt32(_ffmpegSource.Duration.TotalSeconds);
                }

                MediaPlaybackItem playbackItem = _ffmpegSource.CreateMediaPlaybackItem();
                Player.AutoPlay = false;
                _pendingAutoPlayAfterOpen = _autoPlay;
                Interlocked.Increment(ref _sourceGeneration);
                _activePlaybackItem = playbackItem;
                Player.Source = playbackItem;

                // 先将 Player.Source 切换到新集，再释放旧源，避免 MediaPlayer 卸载旧源时触发 DecodingError
                DisposeSourceAndStream(oldSource, oldStream);
                return;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"无缝应用预载源失败，回退常规加载流程.");
                _ffmpegSource = oldSource;
                _localStream = oldStream;
                DisposeSourceAndStream(preloaded, preloadedLocalStream);
            }
        }

        // 2. 常规加载流程（首次播放或未命中预载）
        if (Player is null)
        {
            Player = CreatePlayer();
            Player.AutoPlay = false;
            _pendingAutoPlayAfterOpen = _autoPlay;

            try
            {
                await LoadMediaSourceAsync();
                _element?.SetMediaPlayer(Player);
            }
            catch (Exception ex)
            {
                _pendingAutoPlayAfterOpen = false;
                _logger.ZLogError(ex, $"FFmpeg 加载媒体失败.");
                UpdateState(PlayerState.Failed);
            }
        }
        else
        {
            // 立即暂停旧集；旧源延迟到新 Player.Source 替换后再释放，避免 MediaPlayer 仍在解码时触发 DecodingError
            try
            {
                Player.Pause();
            }
            catch { }

            try
            {
                Player.AutoPlay = false;
                _pendingAutoPlayAfterOpen = _autoPlay;
                await LoadMediaSourceAsync();
            }
            catch (Exception ex)
            {
                _pendingAutoPlayAfterOpen = false;
                _logger.ZLogError(ex, $"FFmpeg 加载媒体失败.");
                UpdateState(PlayerState.Failed);
            }
        }
    }

    private MediaSourceConfig CreateMediaSourceConfig(
        string? decryptionKey = null,
        string? referer = null
    )
    {
        MediaSourceConfig config = new()
        {
            Video = { VideoDecoderMode = VideoDecoderMode.Automatic },
            General =
            {
                FastSeek = true,
                ReadAheadBufferEnabled = true,
                ReadAheadBufferDuration = TimeSpan.FromSeconds(5),
                ReadAheadBufferSize = 4 * 1024 * 1024,
            },
        };

        string? refUrl = !string.IsNullOrEmpty(referer) ? referer : CustomReferer;
        StringBuilder headerSb = new();
        headerSb.Append($"Referer: {refUrl}\r\n");

        string headerStr = headerSb.ToString();
        config.FFmpegOptions["headers"] = headerStr;
        config.FFmpegOptions["referer"] = refUrl;
        config.FFmpegOptions["protocol_whitelist"] = "file,http,https,tcp,tls,crypto";
        config.FFmpegOptions["reconnect"] = 1;
        config.FFmpegOptions["reconnect_streamed"] = 1;
        config.FFmpegOptions["reconnect_on_network_error"] = 1;

        string? key = !string.IsNullOrEmpty(decryptionKey) ? decryptionKey : DecryptionKey;
        if (!string.IsNullOrEmpty(key))
        {
            config.FFmpegOptions["decryption_key"] = key;
        }

        return config;
    }

    private static MediaSourceConfig CreateLocalMediaSourceConfig()
    {
        MediaSourceConfig config = new()
        {
            Video = { VideoDecoderMode = VideoDecoderMode.Automatic },
            General =
            {
                FastSeek = true,
                ReadAheadBufferEnabled = true,
                ReadAheadBufferDuration = TimeSpan.FromSeconds(15),
                ReadAheadBufferSize = 16 * 1024 * 1024,
            },
        };
        return config;
    }

    private static bool TryGetLocalFilePath(string source, out string localPath)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && uri.IsFile)
        {
            localPath = uri.LocalPath;
            return true;
        }

        if (Path.IsPathRooted(source))
        {
            localPath = source;
            return true;
        }

        localPath = string.Empty;
        return false;
    }

    private async Task LoadMediaSourceAsync()
    {
        FFmpegMediaSource? newSource = null;
        IRandomAccessStream? newStream = null;
        string? fallbackUrl = string.IsNullOrEmpty(_videoUrl) ? _audioUrl : _videoUrl;
        if (!string.IsNullOrEmpty(fallbackUrl))
        {
            if (TryGetLocalFilePath(fallbackUrl, out string localPath))
            {
                StorageFile file = await StorageFile.GetFileFromPathAsync(localPath);
                newStream = await file.OpenReadAsync();
                try
                {
                    newSource = await FFmpegMediaSource.CreateFromStreamAsync(
                        newStream,
                        CreateLocalMediaSourceConfig()
                    );
                }
                catch
                {
                    newStream.Dispose();
                    throw;
                }
            }
            else
            {
                MediaSourceConfig config = CreateMediaSourceConfig();
                newSource = await FFmpegMediaSource.CreateFromUriAsync(fallbackUrl, config);
            }
        }

        if (newSource is not null)
        {
            FFmpegMediaSource? oldSource = _ffmpegSource;
            IRandomAccessStream? oldStream = _localStream;

            _ffmpegSource = newSource;
            _localStream = newStream;
            if (_ffmpegSource.Duration > TimeSpan.Zero)
            {
                Duration = Convert.ToInt32(_ffmpegSource.Duration.TotalSeconds);
            }

            MediaPlaybackItem playbackItem = _ffmpegSource.CreateMediaPlaybackItem();
            Interlocked.Increment(ref _sourceGeneration);
            _activePlaybackItem = playbackItem;
            Player?.Source = playbackItem;

            DisposeSourceAndStream(oldSource, oldStream);
        }
    }

    /// <inheritdoc/>
    public override void ReleaseCurrentSource(bool clearSource = true)
    {
        Interlocked.Increment(ref _sourceGeneration);
        _activePlaybackItem = null;
        _pendingAutoPlayAfterOpen = false;
        try
        {
            if (Player is not null)
            {
                Player.Pause();
                if (clearSource)
                {
                    Player.Source = null;
                }
            }
        }
        catch { }

        if (clearSource)
        {
            DisposeActiveSourceAndStream();
        }
    }

    private void DisposeActiveSourceAndStream()
    {
        Interlocked.Increment(ref _sourceGeneration);
        _activePlaybackItem = null;
        FFmpegMediaSource? source = _ffmpegSource;
        IRandomAccessStream? stream = _localStream;
        _ffmpegSource = null;
        _localStream = null;
        DisposeSourceAndStream(source, stream);
    }

    private static void DisposeSourceAndStream(
        FFmpegMediaSource? source,
        IRandomAccessStream? stream
    )
    {
        if (source is not null)
        {
            try
            {
                source.PlaybackSession = null;
                source.Dispose();
            }
            catch { }
        }

        if (stream is not null)
        {
            try
            {
                stream.Dispose();
            }
            catch { }
        }
    }
}
*/
