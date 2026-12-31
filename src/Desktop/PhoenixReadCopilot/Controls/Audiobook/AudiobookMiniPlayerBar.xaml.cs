using System.Numerics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers.Animations;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Services;
using Windows.UI;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Audiobook;

/// <summary>
/// 挂载在 MainTitleBar.RightHeader（Pinner 左侧）的有声听书紧凑迷你播控胶囊（单外壳 + 单封面 Composition Morph 变形）.
/// </summary>
internal sealed partial class AudiobookMiniPlayerBar : UserControl
{
    private const float PillHeight = 40f;
    private const float PillCornerRadius = 20f;
    private const float CollapsedSize = 30f;
    private const float CollapsedCornerRadius = 15f;
    private const float CoverSize = 28f;
    private const double CoverRotationSeconds = 12d;
    private const float CoverExpandedLeft = 6f;
    private const float CoverCollapsedRight = 1f;
    private const double FallbackExpandedWidth = 216d;
    private const double FallbackCompactWidth = 122d;

    private readonly IAudiobookPlaybackService _playback =
        Ioc.Default.GetRequiredService<IAudiobookPlaybackService>();
    private readonly INavigationService _navigationService =
        Ioc.Default.GetRequiredService<INavigationService>();

    private Compositor? _compositor;
    private ShapeVisual? _pillShapeVisual;
    private CompositionRoundedRectangleGeometry? _pillGeometry;
    private CompositionSpriteShape? _pillShape;
    private CompositionColorBrush? _pillFillBrush;
    private CompositionColorBrush? _pillStrokeBrush;
    private Visual? _contentVisual;
    private Visual? _coverVisual;
    private Visual? _coverImageVisual;
    private CompositionScopedBatch? _activeBatch;
    private int _animGeneration;

    private bool _isCollapsed;
    private bool _isCompact;
    private bool _isAnimating;
    private bool _isSuppressedByHostPage;
    private bool _isAttached;
    private double _expandedWidth;
    private string _cachedTip = string.Empty;

    public AudiobookMiniPlayerBar()
    {
        InitializeComponent();
        ActualThemeChanged += OnActualThemeChanged;
    }

    public void SetCompactMode(bool isCompact)
    {
        if (_isCompact == isCompact)
        {
            return;
        }

        _isCompact = isCompact;
        TitleText.Visibility = isCompact ? Visibility.Collapsed : Visibility.Visible;
        OpenPageButton.Padding = isCompact ? new Thickness(2, 0, 2, 0) : new Thickness(2, 0, 2, 0);
        _expandedWidth = 0d;

        if (!_isCollapsed && !_isAnimating)
        {
            RootHost.Width = double.NaN;
        }
    }

    public void SetSuppressedByHostPage(bool suppressed)
    {
        _isSuppressedByHostPage = suppressed;
        UpdateVisibility();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        EnsureCompositionResources();
        UpdateThemeColors();

        if (!_isAttached)
        {
            _isAttached = true;
            _playback.StateChanged += OnPlaybackChanged;
            _playback.PositionChanged += OnPlaybackPositionChanged;
            _playback.SessionClosed += OnPlaybackChanged;
        }

        RefreshVisuals();
        ApplySettledState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CancelActiveAnimation();
        if (_isAttached)
        {
            _isAttached = false;
            _playback.StateChanged -= OnPlaybackChanged;
            _playback.PositionChanged -= OnPlaybackPositionChanged;
            _playback.SessionClosed -= OnPlaybackChanged;
        }

        DisposeCompositionResources();
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        DispatcherQueue.TryEnqueue(UpdateThemeColors);
    }

    private void OnRootHostSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_pillShapeVisual is null || _pillGeometry is null || e.NewSize.Width <= 0)
        {
            return;
        }

        if (!_isCollapsed && !_isAnimating && e.NewSize.Width > CollapsedSize + 8d)
        {
            _expandedWidth = e.NewSize.Width;
            SyncPillGeometryToExpanded((float)e.NewSize.Width);
        }
        else if (!_isAnimating && _isCollapsed)
        {
            _pillShapeVisual.Size = new Vector2((float)e.NewSize.Width, PillHeight);
        }
    }

    private void OnPlaybackChanged(object? sender, EventArgs e) => RefreshVisuals();

    private void OnPlaybackPositionChanged(object? sender, EventArgs e)
    {
        MiniProgressBar.Value = _playback.ProgressPercent;
    }

    private void RefreshVisuals()
    {
        UpdateVisibility();
        if (!_playback.HasActiveSession)
        {
            return;
        }

        CoverVisualImage.Source = _playback.CoverUri;
        string displayTitle = !string.IsNullOrWhiteSpace(_playback.CurrentChapterTitle)
            ? _playback.CurrentChapterTitle
            : _playback.BookTitle;
        TitleText.Text = displayTitle;
        _cachedTip =
            !string.IsNullOrWhiteSpace(_playback.BookTitle)
            && !string.Equals(displayTitle, _playback.BookTitle, StringComparison.Ordinal)
                ? $"{_playback.BookTitle} · {displayTitle}"
                : displayTitle;
        ToolTipService.SetToolTip(OpenPageButton, _cachedTip);
        UpdateCoverAccessibilityAndTooltip();
        MiniProgressBar.Value = _playback.ProgressPercent;

        Symbol symbol = _playback.IsPlaying ? Symbol.Pause : Symbol.Play;
        PlayPauseIcon.Symbol = symbol;
        BufferingRing.IsActive = _playback.IsBuffering;
        BufferingRing.Visibility = _playback.IsBuffering
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void UpdateVisibility()
    {
        bool show = _playback.HasActiveSession && !_isSuppressedByHostPage;
        Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        UpdateCoverRotation(show);
    }

    /// <summary>
    /// 独立旋转按钮内的封面，避免无限循环动画阻塞展开、折叠批次的完成回调.
    /// </summary>
    private void UpdateCoverRotation(bool isVisible)
    {
        if (_coverImageVisual is not { } visual)
        {
            return;
        }

        if (!_playback.HasActiveSession)
        {
            ResetCoverRotation();
            return;
        }

        const string property = nameof(Visual.RotationAngleInDegrees);
        var controller = visual.TryGetAnimationController(property);
        if (!isVisible || !_playback.IsPlaying || _playback.IsBuffering)
        {
            controller?.Pause();
            return;
        }

        if (controller is not null)
        {
            controller.Resume();
            return;
        }

        using var rotation = visual
            .Compositor.CreateScalarKeyFrameAnimation()
            .AddKeyFrame(0f, 0f)
            .AddKeyFrame(1f, 360f, visual.Compositor.GetLinearEase())
            .SetDuration(CoverRotationSeconds)
            .SetIterationBehavior(AnimationIterationBehavior.Forever);
        visual.StartAnimation(property, rotation);
    }

    private void ResetCoverRotation()
    {
        if (_coverImageVisual is { } visual)
        {
            visual.StopAnimation(nameof(Visual.RotationAngleInDegrees));
            visual.RotationAngleInDegrees = 0f;
        }
    }

    private void UpdateCoverAccessibilityAndTooltip()
    {
        if (_isCollapsed)
        {
            string tip = string.IsNullOrWhiteSpace(_cachedTip)
                ? Strings.Resources.AudiobookMiniExpand
                : _cachedTip;
            ToolTipService.SetToolTip(CoverButton, tip);
            AutomationProperties.SetName(CoverButton, Strings.Resources.AudiobookMiniExpand);
        }
        else
        {
            ToolTipService.SetToolTip(CoverButton, _cachedTip);
            AutomationProperties.SetName(CoverButton, Strings.Resources.AudiobookOpenPlayerPage);
        }
    }

    private void EnsureCompositionResources()
    {
        if (_compositor is not null && _pillShapeVisual is not null)
        {
            return;
        }

        _compositor = ElementCompositionPreview.GetElementVisual(PillChromeHost).Compositor;
        _pillFillBrush = _compositor.CreateColorBrush(Color.FromArgb(255, 255, 255, 255));
        _pillStrokeBrush = _compositor.CreateColorBrush(Color.FromArgb(30, 0, 0, 0));

        _pillGeometry = _compositor.CreateRoundedRectangleGeometry();
        _pillGeometry.Offset = Vector2.Zero;
        _pillGeometry.Size = new Vector2(GetTargetExpandedWidth(), PillHeight);
        _pillGeometry.CornerRadius = new Vector2(PillCornerRadius, PillCornerRadius);

        _pillShape = _compositor.CreateSpriteShape(_pillGeometry);
        _pillShape.FillBrush = _pillFillBrush;
        _pillShape.StrokeBrush = _pillStrokeBrush;
        _pillShape.StrokeThickness = 1f;

        _pillShapeVisual = _compositor.CreateShapeVisual();
        _pillShapeVisual.Size = new Vector2(GetTargetExpandedWidth(), PillHeight);
        _pillShapeVisual.Shapes.Add(_pillShape);
        ElementCompositionPreview.SetElementChildVisual(PillChromeHost, _pillShapeVisual);

        ExpandedContent.EnableCompositionTranslation();
        CoverButton.EnableCompositionTranslation();
        _contentVisual = ElementCompositionPreview.GetElementVisual(ExpandedContent);
        _coverVisual = ElementCompositionPreview.GetElementVisual(CoverButton);
        _coverImageVisual = ElementCompositionPreview
            .GetElementVisual(CoverVisualImage)
            .SetCenterPoint(CoverSize / 2f, CoverSize / 2f, 0f);
    }

    private void DisposeCompositionResources()
    {
        ResetCoverRotation();
        _coverImageVisual = null;

        if (PillChromeHost is not null)
        {
            ElementCompositionPreview.SetElementChildVisual(PillChromeHost, null);
        }

        _pillShapeVisual?.Dispose();
        _pillShape?.Dispose();
        _pillGeometry?.Dispose();
        _pillFillBrush?.Dispose();
        _pillStrokeBrush?.Dispose();
        _pillShapeVisual = null;
        _pillShape = null;
        _pillGeometry = null;
        _pillFillBrush = null;
        _pillStrokeBrush = null;
        _contentVisual = null;
        _coverVisual = null;
        _compositor = null;
    }

    private void UpdateThemeColors()
    {
        if (_pillFillBrush is null || _pillStrokeBrush is null)
        {
            return;
        }

        bool isDark = ActualTheme == ElementTheme.Dark;

        _pillFillBrush.Color = isDark
            ? Color.FromArgb(0x0D, 255, 255, 255)
            : Color.FromArgb(0xB3, 255, 255, 255);
        _pillStrokeBrush.Color = isDark
            ? Color.FromArgb(0x19, 0, 0, 0)
            : Color.FromArgb(0x0F, 0, 0, 0);
    }

    private float GetTargetExpandedWidth()
    {
        if (_expandedWidth > CollapsedSize + 8d)
        {
            return (float)_expandedWidth;
        }

        if (!_isCollapsed && RootHost.ActualWidth > CollapsedSize + 8d)
        {
            _expandedWidth = RootHost.ActualWidth;
            return (float)_expandedWidth;
        }

        return (float)(_isCompact ? FallbackCompactWidth : FallbackExpandedWidth);
    }

    private void SyncPillGeometryToExpanded(float width)
    {
        if (_pillShapeVisual is null || _pillGeometry is null)
        {
            return;
        }

        _pillShapeVisual.Size = new Vector2(width, PillHeight);
        _pillGeometry.Offset = new Vector2(0.5f, 0.5f);
        _pillGeometry.Size = new Vector2(Math.Max(0f, width - 1f), PillHeight - 1f);
        _pillGeometry.CornerRadius = new Vector2(PillCornerRadius, PillCornerRadius);
        _pillShapeVisual.Opacity = 1f;
    }

    private void ApplySettledState()
    {
        if (_pillShapeVisual is null || _contentVisual is null || _coverVisual is null)
        {
            return;
        }

        _isAnimating = false;
        if (_isCollapsed)
        {
            RootHost.Width = CollapsedSize;
            ExpandedContent.Visibility = Visibility.Collapsed;
            ExpandedContent.IsHitTestVisible = false;
            _contentVisual.Opacity = 0f;
            _contentVisual.SetTranslation(new Vector3(10f, 0f, 0f));

            CoverButton.HorizontalAlignment = HorizontalAlignment.Right;
            CoverButton.Margin = new Thickness(0, 0, CoverCollapsedRight, 0);
            _coverVisual.SetTranslation(Vector3.Zero);

            _pillShapeVisual.Opacity = 0f;
            _pillShapeVisual.Size = new Vector2(CollapsedSize, PillHeight);
        }
        else
        {
            RootHost.Width = double.NaN;
            ExpandedContent.Visibility = Visibility.Visible;
            ExpandedContent.IsHitTestVisible = true;
            _contentVisual.Opacity = 1f;
            _contentVisual.SetTranslation(Vector3.Zero);

            CoverButton.HorizontalAlignment = HorizontalAlignment.Left;
            CoverButton.Margin = new Thickness(CoverExpandedLeft, 0, 0, 0);
            _coverVisual.SetTranslation(Vector3.Zero);

            SyncPillGeometryToExpanded(GetTargetExpandedWidth());
        }

        UpdateCoverAccessibilityAndTooltip();
    }

    private void PlayMorphTransition(bool collapse)
    {
        EnsureCompositionResources();
        if (
            _compositor is null
            || _pillShapeVisual is null
            || _pillGeometry is null
            || _contentVisual is null
            || _coverVisual is null
        )
        {
            ApplySettledState();
            return;
        }

        bool wasAnimating = _isAnimating;
        float startCoverX = _coverVisual.GetTranslation().X;
        float startContentOpacity = _contentVisual.Opacity;
        float startContentX = _contentVisual.GetTranslation().X;
        float startPillOpacity = _pillShapeVisual.Opacity;
        Vector2 startOffset = _pillGeometry.Offset;
        Vector2 startSize = _pillGeometry.Size;
        Vector2 startRadius = _pillGeometry.CornerRadius;

        CancelActiveAnimation();

        float expandedWidth = GetTargetExpandedWidth();
        float coverCollapsedX = Math.Max(
            0f,
            expandedWidth - CoverCollapsedRight - CoverSize - CoverExpandedLeft
        );
        Vector2 expandedOffset = new(0.5f, 0.5f);
        Vector2 expandedSize = new(Math.Max(0f, expandedWidth - 1f), PillHeight - 1f);
        Vector2 expandedRadius = new(PillCornerRadius, PillCornerRadius);

        float collapsedOffsetY = (PillHeight - CollapsedSize) * 0.5f;
        Vector2 collapsedOffset = new(
            Math.Max(0f, expandedWidth - CollapsedSize),
            collapsedOffsetY
        );
        Vector2 collapsedSize = new(CollapsedSize, CollapsedSize);
        Vector2 collapsedRadius = new(CollapsedCornerRadius, CollapsedCornerRadius);

        // 切换瞬间统一把 CoverButton 放在左对齐基准坐标，确保往返动画共享同一坐标系
        RootHost.Width = expandedWidth;
        ExpandedContent.Visibility = Visibility.Visible;
        ExpandedContent.IsHitTestVisible = !collapse;
        CoverButton.HorizontalAlignment = HorizontalAlignment.Left;
        CoverButton.Margin = new Thickness(CoverExpandedLeft, 0, 0, 0);
        _pillShapeVisual.Size = new Vector2(expandedWidth, PillHeight);

        if (!wasAnimating)
        {
            if (collapse)
            {
                startCoverX = 0f;
                startContentOpacity = 1f;
                startContentX = 0f;
                startPillOpacity = 1f;
                startOffset = expandedOffset;
                startSize = expandedSize;
                startRadius = expandedRadius;
            }
            else
            {
                startCoverX = coverCollapsedX;
                startContentOpacity = 0f;
                startContentX = 10f;
                startPillOpacity = 0f;
                startOffset = collapsedOffset;
                startSize = collapsedSize;
                startRadius = collapsedRadius;
            }
        }

        _coverVisual.SetTranslation(new Vector3(startCoverX, 0f, 0f));
        _contentVisual.Opacity = startContentOpacity;
        _contentVisual.SetTranslation(new Vector3(startContentX, 0f, 0f));
        _pillShapeVisual.Opacity = startPillOpacity;
        _pillGeometry.Offset = startOffset;
        _pillGeometry.Size = startSize;
        _pillGeometry.CornerRadius = startRadius;

        CubicBezierEasingFunction ease = _compositor.GetCachedFluentEntranceEase();
        TimeSpan morphDuration = collapse
            ? TimeSpan.FromMilliseconds(220)
            : TimeSpan.FromMilliseconds(260);

        int gen = ++_animGeneration;
        _isAnimating = true;

        CompositionScopedBatch batch = _compositor.CreateScopedBatch(
            CompositionBatchTypes.Animation
        );
        _activeBatch = batch;
        batch.Completed += (_, _) =>
        {
            if (gen != _animGeneration)
            {
                return;
            }

            DetachActiveBatch();
            ApplySettledState();
        };

        // 1. 外壳圆角矩形几何变形
        Vector2KeyFrameAnimation offsetAnim = _compositor.CreateVector2KeyFrameAnimation();
        offsetAnim.InsertKeyFrame(0f, startOffset);
        offsetAnim.InsertKeyFrame(1f, collapse ? collapsedOffset : expandedOffset, ease);
        offsetAnim.Duration = morphDuration;
        _pillGeometry.StartAnimation("Offset", offsetAnim);

        Vector2KeyFrameAnimation sizeAnim = _compositor.CreateVector2KeyFrameAnimation();
        sizeAnim.InsertKeyFrame(0f, startSize);
        sizeAnim.InsertKeyFrame(1f, collapse ? collapsedSize : expandedSize, ease);
        sizeAnim.Duration = morphDuration;
        _pillGeometry.StartAnimation("Size", sizeAnim);

        Vector2KeyFrameAnimation radiusAnim = _compositor.CreateVector2KeyFrameAnimation();
        radiusAnim.InsertKeyFrame(0f, startRadius);
        radiusAnim.InsertKeyFrame(1f, collapse ? collapsedRadius : expandedRadius, ease);
        radiusAnim.Duration = morphDuration;
        _pillGeometry.StartAnimation("CornerRadius", radiusAnim);

        ScalarKeyFrameAnimation pillOpacityAnim = _compositor.CreateScalarKeyFrameAnimation();
        pillOpacityAnim.InsertKeyFrame(0f, startPillOpacity);
        pillOpacityAnim.InsertKeyFrame(1f, collapse ? 0f : 1f, ease);
        pillOpacityAnim.Duration = collapse
            ? TimeSpan.FromMilliseconds(180)
            : TimeSpan.FromMilliseconds(200);
        _pillShapeVisual.StartAnimation("Opacity", pillOpacityAnim);

        // 2. 唯一封面平移
        Vector3KeyFrameAnimation coverAnim = _compositor.CreateVector3KeyFrameAnimation();
        coverAnim.InsertKeyFrame(0f, new Vector3(startCoverX, 0f, 0f));
        coverAnim.InsertKeyFrame(1f, new Vector3(collapse ? coverCollapsedX : 0f, 0f, 0f), ease);
        coverAnim.Duration = morphDuration;
        _coverVisual.StartAnimation(CompositionFactory.TRANSLATION, coverAnim);

        // 3. 标题、按钮与进度条淡入/淡出 + 微位移
        ScalarKeyFrameAnimation contentOpacityAnim = _compositor.CreateScalarKeyFrameAnimation();
        contentOpacityAnim.InsertKeyFrame(0f, startContentOpacity);
        contentOpacityAnim.InsertKeyFrame(1f, collapse ? 0f : 1f, ease);
        if (!collapse)
        {
            contentOpacityAnim.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            contentOpacityAnim.DelayTime = TimeSpan.FromMilliseconds(55);
            contentOpacityAnim.Duration = TimeSpan.FromMilliseconds(195);
        }
        else
        {
            contentOpacityAnim.Duration = TimeSpan.FromMilliseconds(105);
        }
        _contentVisual.StartAnimation("Opacity", contentOpacityAnim);

        Vector3KeyFrameAnimation contentTransAnim = _compositor.CreateVector3KeyFrameAnimation();
        contentTransAnim.InsertKeyFrame(0f, new Vector3(startContentX, 0f, 0f));
        contentTransAnim.InsertKeyFrame(1f, new Vector3(collapse ? 10f : 0f, 0f, 0f), ease);
        if (!collapse)
        {
            contentTransAnim.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            contentTransAnim.DelayTime = TimeSpan.FromMilliseconds(55);
            contentTransAnim.Duration = TimeSpan.FromMilliseconds(195);
        }
        else
        {
            contentTransAnim.Duration = TimeSpan.FromMilliseconds(120);
        }
        _contentVisual.StartAnimation(CompositionFactory.TRANSLATION, contentTransAnim);

        batch.End();
        UpdateCoverAccessibilityAndTooltip();
    }

    private void CancelActiveAnimation()
    {
        ++_animGeneration;
        DetachActiveBatch();

        _pillGeometry?.StopAnimation("Offset");
        _pillGeometry?.StopAnimation("Size");
        _pillGeometry?.StopAnimation("CornerRadius");
        _pillShapeVisual?.StopAnimation("Opacity");
        _coverVisual?.StopAnimation(CompositionFactory.TRANSLATION);
        _contentVisual?.StopAnimation("Opacity");
        _contentVisual?.StopAnimation(CompositionFactory.TRANSLATION);
    }

    private void DetachActiveBatch()
    {
        _activeBatch?.Dispose();
        _activeBatch = null;
    }

    private void OnCoverButtonClick(object sender, RoutedEventArgs e)
    {
        if (_isCollapsed)
        {
            _isCollapsed = false;
            PlayMorphTransition(collapse: false);
            return;
        }

        OnOpenPageClick(sender, e);
    }

    private void OnOpenPageClick(object sender, RoutedEventArgs e)
    {
        if (!_playback.HasActiveSession || string.IsNullOrWhiteSpace(_playback.SourceAudiobookId))
        {
            return;
        }

        if (
            _navigationService is NavigationService navService
            && navService.OverlayFrame?.BackStack.LastOrDefault() is { } prev
            && prev.SourcePageType == typeof(AudiobookPage)
            && prev.Parameter is AudiobookNavigationArgs prevArgs
            && string.Equals(
                prevArgs.AudiobookId,
                _playback.SourceAudiobookId,
                StringComparison.Ordinal
            )
        )
        {
            _navigationService.GoBack();
            return;
        }

        AudiobookNavigationArgs args = new(
            _playback.SourceAudiobookId,
            _playback.BookTitle,
            _playback.CoverUri,
            _playback.Details?.Audiobook,
            _playback.RelatedNovelId,
            IsIncognito: _playback.IsIncognito,
            PreferAiMode: _playback.IsAiMode
                && string.Equals(
                    _playback.SourceAudiobookId,
                    _playback.RelatedNovelId,
                    StringComparison.Ordinal
                ),
            AutoStartPlayback: true,
            LocalEntry: _playback.LocalEntry
        );
        _navigationService.NavigateToOver(typeof(AudiobookPage), args);
    }

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) =>
        _ = _playback.TogglePlayPauseAsync();

    private void OnToggleCollapseClick(object sender, RoutedEventArgs e)
    {
        _isCollapsed = !_isCollapsed;
        PlayMorphTransition(collapse: _isCollapsed);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) =>
        _ = _playback.StopAndClearAsync();
}
