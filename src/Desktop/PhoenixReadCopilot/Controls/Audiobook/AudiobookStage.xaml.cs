using System.ComponentModel;
using System.Net;
using System.Numerics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers.Media;
using PhoenixReadCopilot.ViewModels.View;
using Windows.Graphics.Imaging;
using Windows.UI;
using ZLogger;

namespace PhoenixReadCopilot.Controls.Audiobook;

/// <summary>
/// 有声听书主舞台（无顶栏；支持 Win2D 封面渐变/高斯模糊背景、大封面舞台、以及句/短语级高亮同步字幕）.
/// </summary>
internal sealed partial class AudiobookStage : UserControl
{
    private readonly record struct ParagraphEntry(int RawIndex, string Text, TextBlock Block);

    private readonly ILogger<AudiobookStage> _logger = Ioc.Default.GetRequiredService<
        ILogger<AudiobookStage>
    >();
    private readonly List<ParagraphEntry> _paragraphs = [];
    private readonly Dictionary<int, int> _rawToListIndex = [];

    private AudiobookPageViewModel? _attachedVm;
    private Compositor? _compositor;
    private ContainerVisual? _gradientContainer;
    private SpriteVisual? _gradVisualA;
    private SpriteVisual? _gradVisualB;
    private CompositionLinearGradientBrush? _gradBrushA;
    private CompositionLinearGradientBrush? _gradBrushB;
    private bool _useGradA = true;
    private bool _useBlurA = true;
    private Uri? _loadedCoverUri;
    private byte[]? _cachedCoverBytes;
    private CancellationTokenSource? _bgCts;
    private TextBlock? _highlightedBlock;
    private SolidColorBrush? _activeHighlightBg;
    private SolidColorBrush? _activeHighlightFg;
    private SolidColorBrush? _normalFg;
    private SolidColorBrush? _secondaryFg;
    private bool _isCompactLayout;

    public AudiobookPageViewModel? ViewModel
    {
        get => (AudiobookPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(AudiobookPageViewModel),
        typeof(AudiobookStage),
        new PropertyMetadata(null, (d, e) =>
            ((AudiobookStage)d).AttachViewModel(e.NewValue as AudiobookPageViewModel)
        )
    );

    public AudiobookStage()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => OnThemeChanged();
    }

    public void SetCompactLayout(bool isCompact)
    {
        _isCompactLayout = isCompact;
        SubtitleHost.Margin = isCompact
            ? new Thickness(16, 16, 16, 20)
            : new Thickness(48, 40, 48, 80);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _compositor = ElementCompositionPreview.GetElementVisual(GradientLayer).Compositor;
        RefreshBrushes();
        AttachViewModel(ViewModel);
        RebuildStageContent();
        UpdateHighlightVisual(_attachedVm?.CurrentHighlight);
        _ = UpdateBackgroundAsync(forceReloadBytes: false);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ClearActiveHighlight();
        CancelBackgroundWork();
        DetachViewModel();
        DisposeGradientVisuals();
    }

    private void AttachViewModel(AudiobookPageViewModel? vm)
    {
        if (ReferenceEquals(_attachedVm, vm))
        {
            return;
        }

        DetachViewModel();
        _attachedVm = vm;
        if (_attachedVm is not null)
        {
            _attachedVm.PropertyChanged += OnVmPropertyChanged;
            _attachedVm.BackgroundModeChanged += OnBackgroundModeChanged;
            _attachedVm.StageContentChanged += OnStageContentChanged;
            RebuildStageContent();
            UpdateHighlightVisual(_attachedVm.CurrentHighlight);
            _ = UpdateBackgroundAsync(forceReloadBytes: true);
        }
    }

    private void DetachViewModel()
    {
        if (_attachedVm is null)
        {
            return;
        }

        _attachedVm.PropertyChanged -= OnVmPropertyChanged;
        _attachedVm.BackgroundModeChanged -= OnBackgroundModeChanged;
        _attachedVm.StageContentChanged -= OnStageContentChanged;
        _attachedVm = null;
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AudiobookPageViewModel.CurrentHighlight):
                UpdateHighlightVisual(_attachedVm?.CurrentHighlight);
                break;
            case nameof(AudiobookPageViewModel.SubtitleFontSize):
                ApplySubtitleFontSize();
                break;
            case nameof(AudiobookPageViewModel.CoverUri):
                _ = UpdateBackgroundAsync(forceReloadBytes: true);
                break;
            case nameof(AudiobookPageViewModel.HasTimepoints):
            case nameof(AudiobookPageViewModel.CurrentDocument):
                RebuildStageContent();
                break;
        }
    }

    private void OnBackgroundModeChanged(object? sender, AudiobookBackgroundMode mode)
    {
        _ = UpdateBackgroundAsync(forceReloadBytes: false);
    }

    private void OnStageContentChanged(object? sender, EventArgs e)
    {
        RebuildStageContent();
        UpdateHighlightVisual(_attachedVm?.CurrentHighlight);
    }

    private void OnThemeChanged()
    {
        RefreshBrushes();
        ApplyBlurOverlayBrush();
        UpdateHighlightVisual(_attachedVm?.CurrentHighlight);
        if (_attachedVm?.BackgroundMode == AudiobookBackgroundMode.Gradient)
        {
            _ = UpdateBackgroundAsync(forceReloadBytes: false);
        }
    }

    private void RefreshBrushes()
    {
        bool isDark = ActualTheme == ElementTheme.Dark;
        Color accent = isDark ? Color.FromArgb(90, 96, 205, 255) : Color.FromArgb(72, 0, 120, 212);
        if (
            Application.Current.Resources.TryGetValue("SystemAccentColor", out object? res)
            && res is Color accentColor
        )
        {
            accent = Color.FromArgb(
                isDark ? (byte)96 : (byte)64,
                accentColor.R,
                accentColor.G,
                accentColor.B
            );
        }

        _activeHighlightBg = new SolidColorBrush(accent);
        _activeHighlightFg = isDark
            ? new SolidColorBrush(Color.FromArgb(255, 255, 255, 255))
            : new SolidColorBrush(Color.FromArgb(255, 16, 16, 16));
        _normalFg = isDark
            ? new SolidColorBrush(Color.FromArgb(230, 245, 245, 245))
            : new SolidColorBrush(Color.FromArgb(230, 28, 28, 28));
        _secondaryFg = isDark
            ? new SolidColorBrush(Color.FromArgb(145, 220, 220, 220))
            : new SolidColorBrush(Color.FromArgb(145, 64, 64, 64));
    }

    private TextHighlighter CreateActiveHighlighter(int start, int length)
    {
        TextHighlighter highlighter = new()
        {
            Background = _activeHighlightBg,
            Foreground = _activeHighlightFg,
        };
        highlighter.Ranges.Add(new TextRange(start, length));
        return highlighter;
    }

    private void ClearActiveHighlight()
    {
        if (_highlightedBlock is not null)
        {
            _highlightedBlock.TextHighlighters.Clear();
            if (!ReferenceEquals(_highlightedBlock, SubtitleChapterHeading))
            {
                _highlightedBlock.Foreground = _secondaryFg;
                _highlightedBlock.FontWeight = FontWeights.Normal;
            }

            _highlightedBlock = null;
        }

        SubtitleChapterHeading.TextHighlighters.Clear();
    }

    private void RebuildStageContent()
    {
        ClearActiveHighlight();
        _paragraphs.Clear();
        _rawToListIndex.Clear();
        SubtitleParagraphsPanel.Children.Clear();

        if (
            _attachedVm is null
            || !_attachedVm.HasTimepoints
            || _attachedVm.CurrentDocument is not { } doc
        )
        {
            CoverStage.Visibility = Visibility.Visible;
            SubtitleStage.Visibility = Visibility.Collapsed;
            return;
        }

        CoverStage.Visibility = Visibility.Collapsed;
        SubtitleStage.Visibility = Visibility.Visible;

        double fontSize = Math.Clamp(_attachedVm.SubtitleFontSize, 14d, 36d);
        SubtitleChapterHeading.Text = doc.Title;
        SubtitleChapterHeading.FontSize = fontSize + 6d;
        SubtitleChapterHeading.Foreground = _normalFg;

        for (int i = 0; i < doc.Paragraphs.Count; i++)
        {
            NovelParagraph p = doc.Paragraphs[i];
            TextBlock tb = new()
            {
                Text = p.Text,
                FontSize = fontSize,
                LineHeight = fontSize * 1.65,
                TextWrapping = TextWrapping.Wrap,
                Foreground = _secondaryFg,
                Tag = p.RawIndex,
            };
            tb.Tapped += OnParagraphTapped;
            _rawToListIndex[p.RawIndex] = i;
            _paragraphs.Add(new ParagraphEntry(p.RawIndex, p.Text, tb));
            SubtitleParagraphsPanel.Children.Add(tb);
        }

        SubtitleStage.ChangeView(null, 0, null, true);
    }

    private void ApplySubtitleFontSize()
    {
        if (_attachedVm is null)
        {
            return;
        }

        double fontSize = Math.Clamp(_attachedVm.SubtitleFontSize, 14d, 36d);
        SubtitleChapterHeading.FontSize = fontSize + 6d;
        foreach (ParagraphEntry entry in _paragraphs)
        {
            entry.Block.FontSize = fontSize;
            entry.Block.LineHeight = fontSize * 1.65;
        }
    }

    private void UpdateHighlightVisual(AudiobookHighlightState? state)
    {
        ClearActiveHighlight();

        if (state is null || !state.HasTimepoints || _paragraphs.Count == 0)
        {
            return;
        }

        if (state.IsTitle)
        {
            int len = SubtitleChapterHeading.Text.Length;
            if (len > 0)
            {
                SubtitleChapterHeading.TextHighlighters.Add(CreateActiveHighlighter(0, len));
                _highlightedBlock = SubtitleChapterHeading;
            }
            return;
        }

        int listIdx;
        if (state.UseZeroBasedBodyIndex)
        {
            if (state.StartParagraphIndex < 0 || state.StartParagraphIndex >= _paragraphs.Count)
            {
                return;
            }

            listIdx = state.StartParagraphIndex;
        }
        else if (!_rawToListIndex.TryGetValue(state.StartParagraphIndex, out listIdx))
        {
            // 兜底尝试按 Index 直接匹配（兼容无重复标题的章节）
            if (state.StartParagraphIndex >= 0 && state.StartParagraphIndex < _paragraphs.Count)
            {
                listIdx = state.StartParagraphIndex;
            }
            else
            {
                return;
            }
        }

        ParagraphEntry entry = _paragraphs[listIdx];
        TextBlock tb = entry.Block;
        tb.Foreground = _normalFg;

        int textLen = entry.Text.Length;
        if (textLen > 0)
        {
            int start = Math.Clamp(state.StartParagraphOffset, 0, textLen);
            int end =
                state.EndParagraphIndex == state.StartParagraphIndex
                && state.EndParagraphOffset > start
                    ? Math.Clamp(state.EndParagraphOffset, start, textLen)
                    : textLen;
            int length = end - start;
            if (length <= 0)
            {
                start = 0;
                length = textLen;
            }

            tb.TextHighlighters.Add(CreateActiveHighlighter(start, length));
            _highlightedBlock = tb;
        }

        if (_attachedVm?.AutoScrollSubtitle == true)
        {
            tb.StartBringIntoView(
                new BringIntoViewOptions { VerticalAlignmentRatio = 0.42, AnimationDesired = true }
            );
        }
    }

    private void OnParagraphTapped(object sender, TappedRoutedEventArgs e)
    {
        if (_attachedVm is null || sender is not TextBlock { Tag: int rawIndex })
        {
            return;
        }

        IReadOnlyList<AudiobookTimepoint> points = _attachedVm.Playback.CurrentTimepoints;
        AudiobookTimepoint? match = points.FirstOrDefault(tp =>
            !tp.IsTitle && tp.StartParagraphIndex == rawIndex
        );
        if (match is not null)
        {
            _ = _attachedVm.Playback.SeekAsync(TimeSpan.FromMilliseconds(match.StartOffsetMs));
        }
    }

    private void OnStageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Vector2 sz = new((float)e.NewSize.Width, (float)e.NewSize.Height);
        if (_gradientContainer is not null)
        {
            _gradientContainer.Size = sz;
        }

        if (_gradVisualA is not null)
        {
            _gradVisualA.Size = sz;
        }

        if (_gradVisualB is not null)
        {
            _gradVisualB.Size = sz;
        }
    }

    private async Task UpdateBackgroundAsync(bool forceReloadBytes)
    {
        if (_attachedVm is null)
        {
            return;
        }

        AudiobookBackgroundMode mode = _attachedVm.BackgroundMode;
        if (mode == AudiobookBackgroundMode.System)
        {
            CancelBackgroundWork();
            HideGradientVisuals();
            BlurLayer.Visibility = Visibility.Collapsed;
            return;
        }

        Uri? coverUri = _attachedVm.CoverUri;
        if (coverUri is null)
        {
            HideGradientVisuals();
            BlurLayer.Visibility = Visibility.Collapsed;
            return;
        }

        CancelBackgroundWork();
        CancellationTokenSource cts = new();
        _bgCts = cts;
        CancellationToken ct = cts.Token;
        DispatcherQueue dispatcherQueue = DispatcherQueue;

        try
        {
            byte[]? bytes = _cachedCoverBytes;
            if (!Equals(coverUri, _loadedCoverUri) || bytes is null || bytes.Length == 0)
            {
                bytes = await LoadCoverBytesAsync(coverUri, ct);
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (bytes is null || bytes.Length == 0)
                {
                    _logger.ZLogWarning($"加载有声书封面字节为空: cover={coverUri}");
                    return;
                }

                _loadedCoverUri = coverUri;
                _cachedCoverBytes = bytes;
            }

            if (mode == AudiobookBackgroundMode.Gradient)
            {
                BlurLayer.Visibility = Visibility.Collapsed;
                List<Color> palette = await CoverVisualHelper
                    .ExtractColorsAsync(bytes, maxColors: 6, ct)
                    .ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (palette.Count == 0)
                {
                    _logger.ZLogWarning(
                        $"有声书封面取色结果为空，将使用回退渐变: cover={coverUri}"
                    );
                }

                dispatcherQueue.TryEnqueue(() =>
                {
                    if (!ct.IsCancellationRequested)
                    {
                        ApplyGradientColors(palette);
                    }
                });
            }
            else if (mode == AudiobookBackgroundMode.Blur)
            {
                HideGradientVisuals();
                SoftwareBitmap? blurred = await CoverVisualHelper
                    .CreateBlurredCoverBitmapAsync(bytes, 180, 22f, ct)
                    .ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                {
                    blurred?.Dispose();
                    return;
                }

                if (blurred is null)
                {
                    _logger.ZLogWarning($"生成有声书模糊封面失败: cover={coverUri}");
                    return;
                }

                dispatcherQueue.TryEnqueue(async () =>
                {
                    if (ct.IsCancellationRequested)
                    {
                        blurred.Dispose();
                        return;
                    }

                    try
                    {
                        await ApplyBlurredBitmapAsync(blurred);
                    }
                    catch (Exception ex)
                    {
                        _logger.ZLogWarning(ex, $"应用有声书模糊封面失败: cover={coverUri}");
                    }
                });
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _logger.ZLogWarning(ex, $"更新有声书背景失败: mode={mode}, cover={coverUri}");
        }
    }

    private void ApplyGradientColors(IReadOnlyList<Color> palette)
    {
        if (_compositor is null)
        {
            return;
        }

        Vector2 sz = new((float)RootStage.ActualWidth, (float)RootStage.ActualHeight);
        if (_gradientContainer is null)
        {
            _gradientContainer = _compositor.CreateContainerVisual();
            ElementCompositionPreview.SetElementChildVisual(GradientLayer, _gradientContainer);
            _gradVisualA = _compositor.CreateSpriteVisual();
            _gradVisualB = _compositor.CreateSpriteVisual();
            _gradVisualA.Opacity = 0f;
            _gradVisualB.Opacity = 0f;
            _gradientContainer.Children.InsertAtTop(_gradVisualA);
            _gradientContainer.Children.InsertAtTop(_gradVisualB);
        }

        _gradientContainer.Size = sz;
        _gradVisualA!.Size = sz;
        _gradVisualB!.Size = sz;

        bool isDark = ActualTheme == ElementTheme.Dark;
        List<Color> colors = CoverVisualHelper.BuildBackgroundGradientColors(palette, isDark);
        string hexStops = string.Join(
            ", ",
            colors.Select(c => $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}")
        );
        _logger.ZLogInformation(
            $"应用有声书取色渐变: palette={palette.Count}, stops=[{hexStops}], size={sz.X:0}x{sz.Y:0}, dark={isDark}"
        );

        SpriteVisual target = _useGradA ? _gradVisualA! : _gradVisualB!;
        SpriteVisual old = _useGradA ? _gradVisualB! : _gradVisualA!;

        CompositionLinearGradientBrush brush = _compositor.CreateLinearGradientBrush();
        brush.StartPoint = new Vector2(0f, 0f);
        brush.EndPoint = new Vector2(1f, 1f);
        for (int i = 0; i < colors.Count; i++)
        {
            float offset = colors.Count > 1 ? (float)i / (colors.Count - 1) : 0f;
            brush.ColorStops.Add(_compositor.CreateColorGradientStop(offset, colors[i]));
        }

        if (_useGradA)
        {
            _gradBrushA?.Dispose();
            _gradBrushA = brush;
        }
        else
        {
            _gradBrushB?.Dispose();
            _gradBrushB = brush;
        }

        target.Brush = brush;

        ScalarKeyFrameAnimation fadeIn = _compositor.CreateScalarKeyFrameAnimation();
        fadeIn.InsertKeyFrame(0f, 0f);
        fadeIn.InsertKeyFrame(1f, 0.85f);
        fadeIn.Duration = TimeSpan.FromMilliseconds(750);

        ScalarKeyFrameAnimation fadeOut = _compositor.CreateScalarKeyFrameAnimation();
        fadeOut.InsertKeyFrame(0f, old.Opacity);
        fadeOut.InsertKeyFrame(1f, 0f);
        fadeOut.Duration = TimeSpan.FromMilliseconds(750);

        target.StartAnimation("Opacity", fadeIn);
        old.StartAnimation("Opacity", fadeOut);
        _useGradA = !_useGradA;
    }

    private async Task ApplyBlurredBitmapAsync(SoftwareBitmap bitmap)
    {
        using (bitmap)
        {
            SoftwareBitmapSource source = new();
            await source.SetBitmapAsync(bitmap);
            ApplyBlurOverlayBrush();
            BlurLayer.Visibility = Visibility.Visible;

            Image target = _useBlurA ? BlurImageA : BlurImageB;
            Image old = _useBlurA ? BlurImageB : BlurImageA;
            target.Source = source;
            target.Opacity = 1d;
            old.Opacity = 0d;
            _useBlurA = !_useBlurA;
        }
    }

    private void ApplyBlurOverlayBrush()
    {
        bool isDark = ActualTheme == ElementTheme.Dark;
        BlurOverlay.Background = isDark
            ? new SolidColorBrush(Color.FromArgb(140, 16, 16, 20))
            : new SolidColorBrush(Color.FromArgb(155, 248, 248, 252));
    }

    private void HideGradientVisuals()
    {
        if (_compositor is null)
        {
            return;
        }

        foreach (SpriteVisual? v in new[] { _gradVisualA, _gradVisualB })
        {
            if (v is not null)
            {
                ScalarKeyFrameAnimation fadeOut = _compositor.CreateScalarKeyFrameAnimation();
                fadeOut.InsertKeyFrame(0f, v.Opacity);
                fadeOut.InsertKeyFrame(1f, 0f);
                fadeOut.Duration = TimeSpan.FromMilliseconds(350);
                v.StartAnimation("Opacity", fadeOut);
            }
        }
    }

    private void DisposeGradientVisuals()
    {
        _gradBrushA?.Dispose();
        _gradBrushB?.Dispose();
        _gradVisualA?.Dispose();
        _gradVisualB?.Dispose();
        _gradientContainer?.Dispose();
        _gradBrushA = null;
        _gradBrushB = null;
        _gradVisualA = null;
        _gradVisualB = null;
        _gradientContainer = null;
    }

    private static async Task<byte[]?> LoadCoverBytesAsync(Uri coverUri, CancellationToken ct)
    {
        if (coverUri.IsFile)
        {
            string localPath = coverUri.LocalPath;
            return File.Exists(localPath)
                ? await File.ReadAllBytesAsync(localPath, ct).ConfigureAwait(false)
                : null;
        }

        IHttpClientFactory factory = Ioc.Default.GetRequiredService<IHttpClientFactory>();
        using HttpClient http = factory.CreateClient("PhoenixReadClient");

        Uri currentUri = coverUri;
        for (int redirect = 0; redirect < 5; redirect++)
        {
            using HttpResponseMessage response = await http.GetAsync(currentUri, ct)
                .ConfigureAwait(false);
            if (
                response.StatusCode
                    is HttpStatusCode.MovedPermanently
                        or HttpStatusCode.Found
                        or HttpStatusCode.SeeOther
                        or HttpStatusCode.TemporaryRedirect
                        or HttpStatusCode.PermanentRedirect
                && response.Headers.Location is { } location
                && redirect < 4
            )
            {
                currentUri = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
                continue;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        }

        return null;
    }

    private void CancelBackgroundWork()
    {
        CancellationTokenSource? old = Interlocked.Exchange(ref _bgCts, null);
        if (old is not null)
        {
            try
            {
                old.Cancel();
            }
            catch { }
            old.Dispose();
        }
    }
}
