using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Danmaku.Core.Enums;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Helpers;
using Windows.UI;
using ZLogger;
using DanmakuCoreItem = Danmaku.Core.Models.DanmakuItem;

namespace PhoenixReadCopilot.ViewModels.Core;

/// <summary>
/// 弹幕视图模型.
/// </summary>
internal sealed partial class DanmakuViewModel(
    IDanmakuService danmakuService,
    INotificationService notificationService,
    ILogger<DanmakuViewModel> logger,
    ISettingsService settingsService
) : ViewModelBase
{
    private readonly IDanmakuService _danmakuService = danmakuService;
    private readonly INotificationService _notificationService = notificationService;
    private readonly ILogger<DanmakuViewModel> _logger = logger;
    private readonly AppSettings _settings = settingsService.Settings;

    private string _dramaId = string.Empty;
    private string _videoId = string.Empty;
    private string _loadedVideoId = string.Empty;
    private bool _isShortVideo;
    private int _position;
    private int _duration;
    private CancellationTokenSource? _loadCancellationTokenSource;

    /// <summary>
    /// 当前分集弹幕是否已成功加载.
    /// </summary>
    public bool HasLoaded => !string.IsNullOrEmpty(_loadedVideoId) && _loadedVideoId == _videoId;

    /// <summary>
    /// 当前已加载的弹幕列表缓存.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<DanmakuCoreItem> CurrentDanmakus { get; set; } = [];

    [ObservableProperty]
    public partial bool IsShowDanmaku { get; set; }

    [ObservableProperty]
    public partial bool CanShowDanmaku { get; set; }

    [ObservableProperty]
    public partial double DanmakuOpacity { get; set; }

    [ObservableProperty]
    public partial double DanmakuFontSize { get; set; }

    [ObservableProperty]
    public partial string DanmakuFontFamily { get; set; }

    [ObservableProperty]
    public partial double DanmakuArea { get; set; }

    [ObservableProperty]
    public partial double DanmakuSpeed { get; set; }

    [ObservableProperty]
    public partial double DanmakuOutlineSize { get; set; }

    [ObservableProperty]
    public partial double ExtraSpeed { get; set; } = 1;

    [ObservableProperty]
    public partial bool IsDanmakuLimit { get; set; }

    [ObservableProperty]
    public partial bool IsDanmakuBold { get; set; }

    [ObservableProperty]
    public partial bool IsStandardSize { get; set; }

    [ObservableProperty]
    public partial DanmakuLocation Location { get; set; }

    [ObservableProperty]
    public partial Color Color { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial List<DanmakuLocation> Locations { get; set; } =
    [DanmakuLocation.Scroll, DanmakuLocation.Top, DanmakuLocation.Bottom];

    [ObservableProperty]
    public partial List<Color> Colors { get; set; } =
    [
        Microsoft.UI.Colors.White,
        Microsoft.UI.Colors.Red,
        Microsoft.UI.Colors.Orange,
        Microsoft.UI.Colors.Khaki,
        Microsoft.UI.Colors.Yellow,
        Microsoft.UI.Colors.GreenYellow,
        Microsoft.UI.Colors.Green,
        Microsoft.UI.Colors.Blue,
        Microsoft.UI.Colors.Purple,
        Microsoft.UI.Colors.LightBlue,
    ];

    [ObservableProperty]
    public partial List<string> Fonts { get; set; }

    [ObservableProperty]
    public partial bool IsPaused { get; set; }

    /// <summary>
    /// 当弹幕列表添加时触发的事件.
    /// </summary>
    public event EventHandler<IReadOnlyList<DanmakuCoreItem>>? ListAdded;

    /// <summary>
    /// 速度加成改变时触发的事件.
    /// </summary>
    public event EventHandler? ExtraSpeedChanged;

    /// <summary>
    /// 当请求清除弹幕时触发的事件.
    /// </summary>
    public event EventHandler? RequestClearDanmaku;

    /// <summary>
    /// 当请求重绘弹幕时触发的事件.
    /// </summary>
    public event EventHandler? RequestRedrawDanmaku;

    /// <summary>
    /// 当进度更新时触发的事件.
    /// </summary>
    public event EventHandler<int>? ProgressChanged;

    /// <summary>
    /// 暂停弹幕.
    /// </summary>
    public event EventHandler? PauseDanmaku;

    /// <summary>
    /// 恢复弹幕.
    /// </summary>
    public event EventHandler? ResumeDanmaku;

    /// <summary>
    /// 请求添加单条弹幕.
    /// </summary>
    public event EventHandler<string>? RequestAddSingleDanmaku;

    /// <summary>
    /// 请求重置样式.
    /// </summary>
    public event EventHandler? RequestResetStyle;

    /// <summary>
    /// 请求展示冻结帧以防切集闪黑.
    /// </summary>
    public event EventHandler<(byte[] Pixels, int Width, int Height)>? RequestShowFrozenFrame;

    /// <summary>
    /// 重置短剧分集弹幕数据.
    /// </summary>
    public void ResetData(string dramaId, string videoId)
    {
        ClearAll();
        _dramaId = dramaId;
        _videoId = videoId;
        _isShortVideo = false;
        _loadedVideoId = string.Empty;
        ResetData();
    }

    /// <summary>
    /// 重置短视频或合集子视频弹幕数据.
    /// </summary>
    public void ResetShortVideoData(string videoId)
    {
        ClearAll();
        _dramaId = string.Empty;
        _videoId = videoId;
        _isShortVideo = true;
        _loadedVideoId = string.Empty;
        ResetData();
    }

    /// <summary>
    /// 重置数据.
    /// </summary>
    public void ResetData()
    {
        _ = ReloadFontsAsync();
        ResetOptions();
    }

    /// <summary>
    /// 更新进度.
    /// </summary>
    public void UpdatePosition(int position)
    {
        _position = position;
        ProgressChanged?.Invoke(this, position);
    }

    /// <summary>
    /// 暂停.
    /// </summary>
    public void Pause()
    {
        IsPaused = true;
        PauseDanmaku?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 恢复.
    /// </summary>
    public void Resume()
    {
        IsPaused = false;
        ResumeDanmaku?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 重新绘制.
    /// </summary>
    public void Redraw()
    {
        RequestRedrawDanmaku?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 展示切集冻结帧（用于防闪黑过渡）.
    /// </summary>
    public void ShowFrozenFrame(byte[] pixels, int width, int height)
    {
        RequestShowFrozenFrame?.Invoke(this, (pixels, width, height));
    }

    /// <summary>
    /// 清除数据.
    /// </summary>
    public void ClearAll()
    {
        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = null;
        _loadedVideoId = string.Empty;
        CurrentDanmakus = [];
        _duration = 0;
        _dramaId = string.Empty;
        _videoId = string.Empty;
        _isShortVideo = false;
        ClearDanmaku();
    }

    /// <summary>
    /// 清理弹幕.
    /// </summary>
    public void ClearDanmaku() => RequestClearDanmaku?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// 重置样式.
    /// </summary>
    public void ResetStyle() => RequestResetStyle?.Invoke(this, EventArgs.Empty);

    /// <summary>
    /// 是否为空.
    /// </summary>
    /// <returns>结果.</returns>
    public bool IsEmpty() =>
        _isShortVideo
            ? string.IsNullOrEmpty(_videoId)
            : (string.IsNullOrEmpty(_dramaId) || string.IsNullOrEmpty(_videoId));

    public async Task LoadDanmakusAsync(int duration)
    {
        if (
            IsLoading
            || IsEmpty()
            || (_loadedVideoId == _videoId && !string.IsNullOrEmpty(_loadedVideoId))
        )
        {
            return;
        }

        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = new CancellationTokenSource();
        CancellationToken token = _loadCancellationTokenSource.Token;

        IsLoading = true;
        _duration = duration;
        string currentLoadingVideoId = _videoId;
        string currentLoadingDramaId = _dramaId;
        bool currentIsShortVideo = _isShortVideo;

        try
        {
            long durationMs = duration > 0 ? duration * 1000L : 3600000L;
            DanmakuPage page = currentIsShortVideo
                ? await _danmakuService.GetShortVideoDanmakuAsync(
                    currentLoadingVideoId,
                    0,
                    durationMs,
                    cancellationToken: token
                )
                : await _danmakuService.GetDramaEpisodeDanmakuAsync(
                    currentLoadingDramaId,
                    currentLoadingVideoId,
                    0,
                    durationMs,
                    cancellationToken: token
                );

            if (token.IsCancellationRequested)
            {
                return;
            }

            _loadedVideoId = currentLoadingVideoId;

            if (page.Items is { Count: > 0 })
            {
                List<DanmakuCoreItem> danmakus =
                [
                    .. page.Items.Select(item => new DanmakuCoreItem
                    {
                        Id = item.Id,
                        Text = item.Text,
                        StartMs = (uint)Math.Max(0, item.OffsetMs),
                        Mode = DanmakuMode.Rolling,
                        TextColor = Microsoft.UI.Colors.White,
                        BaseFontSize = 24,
                        HasOutline = true,
                    }),
                ];

                CurrentDanmakus = danmakus;
                CanShowDanmaku = true;
                _logger.ZLogInformation(
                    $"[Danmaku] 成功获取弹幕: IsShortVideo={currentIsShortVideo}, 剧集={currentLoadingDramaId}, 分集={currentLoadingVideoId}, 弹幕条数={danmakus.Count}"
                );
                ListAdded?.Invoke(this, danmakus);
            }
            else
            {
                CurrentDanmakus = [];
                _logger.ZLogInformation(
                    $"[Danmaku] 请求完成，视频 {currentLoadingVideoId} 弹幕数量为 0."
                );
            }
        }
        catch (OperationCanceledException)
        {
            // 正常取消（如快速切集、分集重置），静默处理不记日志
        }
        catch (Exception ex)
        {
            _logger.ZLogError(
                ex,
                $"加载视频 {currentLoadingDramaId} | {currentLoadingVideoId} 的弹幕失败."
            );
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// 从本地导出的 XML 弹幕文件加载弹幕.
    /// </summary>
    public async Task LoadLocalDanmakuAsync(string xmlFilePath)
    {
        if (string.IsNullOrWhiteSpace(xmlFilePath) || !File.Exists(xmlFilePath))
        {
            return;
        }

        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = new CancellationTokenSource();
        CancellationToken token = _loadCancellationTokenSource.Token;

        IsLoading = true;
        try
        {
            string xml = await File.ReadAllTextAsync(xmlFilePath, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            XDocument doc = XDocument.Parse(xml);
            List<DanmakuCoreItem> danmakus = [];
            int idx = 0;
            foreach (XElement elem in doc.Descendants("d"))
            {
                string? p = elem.Attribute("p")?.Value;
                string text = elem.Value;
                if (string.IsNullOrWhiteSpace(p) || string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                string[] parts = p.Split(',');
                if (
                    double.TryParse(
                        parts[0],
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double sec
                    )
                )
                {
                    danmakus.Add(
                        new DanmakuCoreItem
                        {
                            Id = (++idx).ToString(),
                            Text = text,
                            StartMs = (uint)Math.Max(0, sec * 1000.0),
                            Mode = DanmakuMode.Rolling,
                            TextColor = Microsoft.UI.Colors.White,
                            BaseFontSize = 24,
                            HasOutline = true,
                        }
                    );
                }
            }

            _loadedVideoId = _videoId;
            CurrentDanmakus = danmakus;
            CanShowDanmaku = danmakus.Count > 0;
            if (danmakus.Count > 0)
            {
                ListAdded?.Invoke(this, danmakus);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"加载本地弹幕 XML 失败: {xmlFilePath}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    public async Task SendDanmakuAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || IsEmpty())
        {
            return;
        }

        string trimmed = text.Trim();
        long offsetMs = Math.Max(0, _position) * 1000L;

        try
        {
            if (_isShortVideo)
            {
                await _danmakuService.SendShortVideoDanmakuAsync(_videoId, trimmed, offsetMs);
            }
            else
            {
                await _danmakuService.SendDramaEpisodeDanmakuAsync(
                    _dramaId,
                    _videoId,
                    trimmed,
                    offsetMs
                );
            }

            RequestAddSingleDanmaku?.Invoke(this, trimmed);
            _notificationService.ShowInAppNotification("弹幕发送成功", NotificationType.Success);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"弹幕发送失败.");
            _notificationService.ShowInAppNotification(
                $"弹幕发送失败: {ex.Message}",
                NotificationType.Error
            );
        }
    }

    private void ResetOptions()
    {
        IsShowDanmaku = _settings.IsShowDanmaku;
        DanmakuOpacity = _settings.DanmakuOpacity;
        DanmakuFontSize = _settings.DanmakuFontSize;
        DanmakuArea = _settings.DanmakuArea;
        DanmakuSpeed = _settings.DanmakuSpeed;
        DanmakuOutlineSize = _settings.DanmakuOutlineSize;
        DanmakuFontFamily = _settings.DanmakuFontFamily;
        IsDanmakuBold = _settings.IsDanmakuBold;
        IsDanmakuLimit = true;
        Location = _settings.DanmakuLocation;
        Color = ColorHelper.HexToColor(
            string.IsNullOrEmpty(_settings.DanmakuColor)
                ? Microsoft.UI.Colors.White.ToString(CultureInfo.InvariantCulture)
                : _settings.DanmakuColor
        );
        IsStandardSize = _settings.IsDanmakuStandardSize;
        ResetStyle();
    }

    /// <summary>
    /// 重新加载系统字体列表.
    /// </summary>
    public async Task ReloadFontsAsync()
    {
        IReadOnlyList<string> fonts = await FontHelper.GetFontsAsync();
        Fonts = [.. fonts];
        string localFont = _settings.DanmakuFontFamily;
        if (!Fonts.Contains(localFont))
        {
            DanmakuFontFamily = "Segoe UI";
        }
    }

    /// <summary>
    /// 重新加载字体 (同步触发).
    /// </summary>
    public void ReloadFonts() => _ = ReloadFontsAsync();

    partial void OnIsShowDanmakuChanged(bool value)
    {
        if (value)
        {
            Redraw();
        }

        _settings.IsShowDanmaku = value;
    }

    partial void OnDanmakuOpacityChanged(double value) => _settings.DanmakuOpacity = value;

    partial void OnDanmakuFontSizeChanged(double value) => _settings.DanmakuFontSize = value;

    partial void OnIsDanmakuBoldChanged(bool value) => _settings.IsDanmakuBold = value;

    partial void OnDanmakuAreaChanged(double value) => _settings.DanmakuArea = value;

    partial void OnDanmakuSpeedChanged(double value) => _settings.DanmakuSpeed = value;

    partial void OnDanmakuOutlineSizeChanged(double value) => _settings.DanmakuOutlineSize = value;

    partial void OnDanmakuFontFamilyChanged(string value) => _settings.DanmakuFontFamily = value;

    partial void OnIsStandardSizeChanged(bool value) => _settings.IsDanmakuStandardSize = value;

    partial void OnLocationChanged(DanmakuLocation value) => _settings.DanmakuLocation = value;

    partial void OnColorChanged(Color value) =>
        _settings.DanmakuColor = value.ToString(CultureInfo.InvariantCulture);

    partial void OnExtraSpeedChanged(double value) =>
        ExtraSpeedChanged?.Invoke(this, EventArgs.Empty);
}
