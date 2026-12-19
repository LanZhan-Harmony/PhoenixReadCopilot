using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Helpers;
using Windows.Graphics.Imaging;
using Windows.Media;
using Windows.Storage.Streams;
using ZLogger;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 系统媒体传输控件（SMTC）服务实现（按播放器实例托管生命周期）.
/// </summary>
internal sealed partial class SmtcService(
    ILogger<SmtcService> logger,
    DispatcherQueue dispatcherQueue
) : ISmtcService
{
    private readonly ILogger<SmtcService> _logger = logger;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly SystemMediaTransportControlsTimelineProperties _timeline = new()
    {
        StartTime = TimeSpan.Zero,
        MinSeekTime = TimeSpan.Zero,
    };

    private SystemMediaTransportControls? _smtc;
    private InMemoryRandomAccessStream? _coverStream;
    private Uri? _lastCoverUri;
    private int _coverGeneration;
    private int _lastTimelinePosition = -1;
    private int _lastTimelineDuration = -1;
    private bool _canPlayPrevious;
    private bool _canPlayNext;
    private bool _isDisposed;

    /// <inheritdoc/>
    public event EventHandler? PlayPauseRequested;

    /// <inheritdoc/>
    public event EventHandler? PreviousRequested;

    /// <inheritdoc/>
    public event EventHandler? NextRequested;

    /// <inheritdoc/>
    public event EventHandler<TimeSpan>? SeekRequested;

    /// <inheritdoc/>
    public void Initialize(nint windowHandle)
    {
        if (_isDisposed || _smtc is not null || windowHandle == 0)
        {
            return;
        }

        try
        {
            _smtc = SystemMediaTransportControlsInterop.GetForWindow(windowHandle);
            _smtc.IsEnabled = true;
            _smtc.IsPlayEnabled = true;
            _smtc.IsPauseEnabled = true;
            _smtc.IsPreviousEnabled = _canPlayPrevious;
            _smtc.IsNextEnabled = _canPlayNext;
            _smtc.ButtonPressed += OnButtonPressed;
            _smtc.PlaybackPositionChangeRequested += OnPlaybackPositionChangeRequested;
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"初始化 SMTC 失败，句柄: {windowHandle}");
            _smtc = null;
        }
    }

    /// <inheritdoc/>
    public void UpdateMedia(
        Uri? coverUri,
        string title,
        string? subtitle = null,
        int position = 0,
        int duration = 0
    )
    {
        if (_isDisposed || _smtc is null)
        {
            return;
        }

        SystemMediaTransportControlsDisplayUpdater updater = _smtc.DisplayUpdater;
        updater.ClearAll();
        updater.Type = MediaPlaybackType.Video;
        updater.AppMediaId = AppIdentityHelper.AppUserModelId;
        updater.VideoProperties.Title = title;
        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            updater.VideoProperties.Subtitle = subtitle;
        }

        if (coverUri is not null && Equals(coverUri, _lastCoverUri) && _coverStream is not null)
        {
            updater.Thumbnail = RandomAccessStreamReference.CreateFromStream(_coverStream);
        }

        updater.Update();
        UpdateTimeline(position, duration, force: true);

        if (coverUri is not null && (!Equals(coverUri, _lastCoverUri) || _coverStream is null))
        {
            _lastCoverUri = coverUri;
            int generation = ++_coverGeneration;
            _ = LoadCoverAsync(coverUri, generation);
        }
    }

    /// <inheritdoc/>
    public void UpdatePlaybackStatus(MediaPlaybackStatus status)
    {
        if (_isDisposed || _smtc is null)
        {
            return;
        }

        _smtc.PlaybackStatus = status;
    }

    /// <inheritdoc/>
    public void UpdateNavigationState(bool canPlayPrevious, bool canPlayNext)
    {
        _canPlayPrevious = canPlayPrevious;
        _canPlayNext = canPlayNext;

        if (_isDisposed || _smtc is null)
        {
            return;
        }

        _smtc.IsPreviousEnabled = canPlayPrevious;
        _smtc.IsNextEnabled = canPlayNext;
    }

    /// <inheritdoc/>
    public void UpdateTimeline(int position, int duration, bool force = false)
    {
        if (_isDisposed || _smtc is null || duration <= 0)
        {
            return;
        }

        int clampedPosition = Math.Clamp(position, 0, duration);
        if (!force && clampedPosition == _lastTimelinePosition && duration == _lastTimelineDuration)
        {
            return;
        }

        _lastTimelinePosition = clampedPosition;
        _lastTimelineDuration = duration;
        _timeline.EndTime = TimeSpan.FromSeconds(duration);
        _timeline.MaxSeekTime = _timeline.EndTime;
        _timeline.Position = TimeSpan.FromSeconds(clampedPosition);
        _smtc.UpdateTimelineProperties(_timeline);
    }

    /// <inheritdoc/>
    public void Reset()
    {
        if (_smtc is not null)
        {
            _smtc.DisplayUpdater.ClearAll();
            _smtc.IsEnabled = false;
            _smtc.ButtonPressed -= OnButtonPressed;
            _smtc.PlaybackPositionChangeRequested -= OnPlaybackPositionChangeRequested;
            _smtc = null;
        }

        _coverGeneration++;
        _lastCoverUri = null;
        _lastTimelinePosition = -1;
        _lastTimelineDuration = -1;
        _coverStream?.Dispose();
        _coverStream = null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        Reset();
    }

    private void OnButtonPressed(
        SystemMediaTransportControls sender,
        SystemMediaTransportControlsButtonPressedEventArgs args
    )
    {
        switch (args.Button)
        {
            case SystemMediaTransportControlsButton.Play:
            case SystemMediaTransportControlsButton.Pause:
                _dispatcherQueue.TryEnqueue(() =>
                    PlayPauseRequested?.Invoke(this, EventArgs.Empty)
                );
                break;
            case SystemMediaTransportControlsButton.Previous:
                _dispatcherQueue.TryEnqueue(() => PreviousRequested?.Invoke(this, EventArgs.Empty));
                break;
            case SystemMediaTransportControlsButton.Next:
                _dispatcherQueue.TryEnqueue(() => NextRequested?.Invoke(this, EventArgs.Empty));
                break;
            default:
                break;
        }
    }

    private void OnPlaybackPositionChangeRequested(
        SystemMediaTransportControls sender,
        PlaybackPositionChangeRequestedEventArgs args
    )
    {
        _dispatcherQueue.TryEnqueue(() =>
            SeekRequested?.Invoke(this, args.RequestedPlaybackPosition)
        );
    }

    private async Task LoadCoverAsync(Uri coverUri, int generation)
    {
        try
        {
            using IRandomAccessStream sourceStream = await OpenCoverStreamAsync(coverUri);

            InMemoryRandomAccessStream memoryStream = new();
            try
            {
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(sourceStream);
                using SoftwareBitmap softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied
                );
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(
                    BitmapEncoder.PngEncoderId,
                    memoryStream
                );
                encoder.SetSoftwareBitmap(softwareBitmap);
                await encoder.FlushAsync();
                memoryStream.Seek(0);
            }
            catch
            {
                memoryStream.Dispose();
                memoryStream = new InMemoryRandomAccessStream();
                sourceStream.Seek(0);
                await RandomAccessStream.CopyAsync(sourceStream, memoryStream);
                memoryStream.Seek(0);
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_isDisposed || _smtc is null || generation != _coverGeneration)
                {
                    memoryStream.Dispose();
                    return;
                }

                _coverStream?.Dispose();
                _coverStream = memoryStream;
                _smtc.DisplayUpdater.Thumbnail = RandomAccessStreamReference.CreateFromStream(
                    _coverStream
                );
                _smtc.DisplayUpdater.Update();
            });
        }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"加载 SMTC 封面流失败: {coverUri}");
        }
    }

    private static async Task<IRandomAccessStream> OpenCoverStreamAsync(Uri coverUri)
    {
        if (coverUri.IsFile)
        {
            string localPath = coverUri.LocalPath;
            if (!File.Exists(localPath))
            {
                throw new FileNotFoundException("SMTC 本地封面文件不存在", localPath);
            }

            FileStream fileStream = new(
                localPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            return fileStream.AsRandomAccessStream();
        }

        RandomAccessStreamReference uriRef = RandomAccessStreamReference.CreateFromUri(coverUri);
        return await uriRef.OpenReadAsync();
    }
}
