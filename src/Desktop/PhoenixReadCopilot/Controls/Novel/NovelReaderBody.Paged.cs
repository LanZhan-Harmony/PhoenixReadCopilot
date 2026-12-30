using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Helpers.Animations;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Novel;

internal sealed partial class NovelReaderBody
{
    private const int MaxPagedFrames = 500;
    private const double SlideDurationSeconds = 0.36d;
    private const double FadeDurationSeconds = 0.28d;

    private readonly List<FrameworkElement> _pagedColumns = [];
    private readonly List<Paragraph> _chapterParagraphElements = [];
    private int _currentSpreadIndex;
    private int _totalSpreads = 1;
    private int _currentColumnCount = 1;

    private void RenderPaged(
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        double viewportWidth,
        double viewportHeight
    )
    {
        ResetPagedVisual();
        PagedStripPanel.Children.Clear();
        _pagedColumns.Clear();
        _chapterParagraphElements.Clear();

        double hPad = Math.Clamp(settings.HorizontalPadding, 16, Math.Max(16, viewportWidth / 4));
        double vPad = Math.Clamp(settings.VerticalPadding, 12, Math.Max(12, viewportHeight / 4));
        double innerWidth = Math.Max(120, viewportWidth - hPad * 2);
        double pageHeight = Math.Max(120, viewportHeight - vPad * 2 - BottomChromeReserve);

        int columnCount = settings.ColumnLayout switch
        {
            NovelColumnLayout.Single => 1,
            NovelColumnLayout.Double => innerWidth >= 600 ? 2 : 1,
            _ => innerWidth >= 900 ? 2 : 1,
        };

        double gap = columnCount == 2 ? Math.Clamp(settings.ColumnGap, 24, 140) : 0;
        double columnWidth =
            columnCount == 2
                ? Math.Min(settings.MaxColumnWidth, (innerWidth - gap) / 2d)
                : Math.Min(settings.MaxColumnWidth, innerWidth);
        columnWidth = Math.Max(120, columnWidth);

        RichTextBlock master = NovelRichTextBuilder.Build(
            doc,
            settings,
            _chapterParagraphElements,
            includeAuthorSpeak: true
        );
        master.Width = columnWidth;
        master.Height = pageHeight;
        ApplyThemeToRichTextBlock(master);

        _pagedColumns.Add(master);
        Grid currentSpread = CreateSpreadGrid(
            viewportWidth,
            viewportHeight,
            vPad,
            columnCount,
            columnWidth,
            gap
        );
        PlaceFrameInSpread(currentSpread, master, columnIndex: 0);
        PagedStripPanel.Children.Add(currentSpread);
        PagedStripPanel.UpdateLayout();

        FrameworkElement lastFrame = master;
        int frameCount = 1;
        while (HasOverflow(lastFrame) && frameCount < MaxPagedFrames)
        {
            RichTextBlockOverflow overflow = new()
            {
                Width = columnWidth,
                Height = pageHeight,
                Margin = new Thickness(0),
            };

            if (lastFrame is RichTextBlock rtb)
            {
                rtb.OverflowContentTarget = overflow;
            }
            else if (lastFrame is RichTextBlockOverflow prevOverflow)
            {
                prevOverflow.OverflowContentTarget = overflow;
            }

            int slotInSpread = frameCount % columnCount;
            if (slotInSpread == 0)
            {
                currentSpread = CreateSpreadGrid(
                    viewportWidth,
                    viewportHeight,
                    vPad,
                    columnCount,
                    columnWidth,
                    gap
                );
                PagedStripPanel.Children.Add(currentSpread);
            }

            PlaceFrameInSpread(currentSpread, overflow, slotInSpread);
            _pagedColumns.Add(overflow);
            overflow.Measure(new Size(columnWidth, pageHeight));
            PagedStripPanel.UpdateLayout();

            lastFrame = overflow;
            frameCount++;
        }

        _totalSpreads = Math.Max(1, PagedStripPanel.Children.Count);
        _currentColumnCount = columnCount;

        int targetSpread = 0;
        if (_hasPendingRestore)
        {
            if (_pendingOpenAtLastPage)
            {
                targetSpread = _totalSpreads - 1;
            }
            else if (_pendingParagraphIndex > 0 && doc.Paragraphs.Count > 0)
            {
                targetSpread = EstimateSpreadForParagraph(doc, _pendingParagraphIndex, columnCount);
            }

            _hasPendingRestore = false;
            _pendingOpenAtLastPage = false;
        }
        else
        {
            targetSpread = Math.Clamp(_currentSpreadIndex, 0, _totalSpreads - 1);
        }

        _currentSpreadIndex = targetSpread;
        int transitionDirection = _pendingTransitionDirection;
        _pendingTransitionDirection = 0;
        if (transitionDirection != 0)
        {
            ApplyChapterEntranceAnimation(viewportWidth, transitionDirection);
        }
        else
        {
            ApplySpreadOffset(viewportWidth, animate: false);
        }

        ReportCurrentPagedPosition();
        ApplySpeechHighlight(_audiobookPlayback?.CurrentHighlight, animateFollow: false);
    }

    private static Grid CreateSpreadGrid(
        double viewportWidth,
        double viewportHeight,
        double vPad,
        int columnCount,
        double columnWidth,
        double gap
    )
    {
        Grid spread = new() { Width = viewportWidth, Height = viewportHeight };
        Grid columnsHost = new()
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, vPad, 0, 0),
        };
        columnsHost.ColumnDefinitions.Add(
            new ColumnDefinition { Width = new GridLength(columnWidth) }
        );
        if (columnCount == 2)
        {
            columnsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            columnsHost.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(columnWidth) }
            );
        }

        spread.Children.Add(columnsHost);
        return spread;
    }

    private static void PlaceFrameInSpread(Grid spread, FrameworkElement frame, int columnIndex)
    {
        if (spread.Children[0] is Grid columnsHost)
        {
            Grid.SetColumn(frame, columnIndex == 0 ? 0 : 2);
            columnsHost.Children.Add(frame);
        }
    }

    private static bool HasOverflow(FrameworkElement frame) =>
        frame switch
        {
            RichTextBlock rtb => rtb.HasOverflowContent,
            RichTextBlockOverflow ov => ov.HasOverflowContent,
            _ => false,
        };

    private int ResolveColumnForPointer(TextPointer pointer)
    {
        if (_pagedColumns.Count == 0)
        {
            return -1;
        }

        FrameworkElement? visualParent = pointer.VisualParent;
        if (visualParent is not null)
        {
            int directIdx = _pagedColumns.IndexOf(visualParent);
            if (directIdx >= 0)
            {
                return directIdx;
            }
        }

        Rect targetRect = pointer.GetCharacterRect(LogicalDirection.Forward);
        if (!targetRect.IsEmpty && visualParent is not null)
        {
            for (int colIdx = 0; colIdx < _pagedColumns.Count; colIdx++)
            {
                try
                {
                    GeneralTransform transform = visualParent.TransformToVisual(
                        _pagedColumns[colIdx]
                    );
                    Rect rel = transform.TransformBounds(
                        new Rect(targetRect.X, targetRect.Y, 1, 1)
                    );
                    if (
                        rel.X >= -10
                        && rel.X <= _pagedColumns[colIdx].ActualWidth + 10
                        && rel.Y >= -10
                        && rel.Y <= _pagedColumns[colIdx].ActualHeight + 10
                    )
                    {
                        return colIdx;
                    }
                }
                catch { }
            }
        }

        return -1;
    }

    private int EstimateSpreadForParagraph(
        NovelChapterDocument doc,
        int paragraphIndex,
        int columnCount
    )
    {
        int clampedPara = Math.Clamp(paragraphIndex, 0, _chapterParagraphElements.Count - 1);
        Paragraph targetPara = _chapterParagraphElements[clampedPara];
        int colIdx = ResolveColumnForPointer(targetPara.ContentStart);
        if (colIdx >= 0)
        {
            return Math.Clamp(colIdx / Math.Max(1, columnCount), 0, _totalSpreads - 1);
        }

        double ratio = (double)clampedPara / Math.Max(1, doc.Paragraphs.Count);
        return Math.Clamp((int)Math.Floor(ratio * _totalSpreads), 0, _totalSpreads - 1);
    }

    private void MoveSpread(int delta)
    {
        if (ViewModel is null || delta == 0)
        {
            return;
        }

        int next = _currentSpreadIndex + delta;
        if (next < 0)
        {
            _ = ViewModel.GoToPreviousChapterAsync(openAtLastPage: true);
            return;
        }

        if (next >= _totalSpreads)
        {
            _ = ViewModel.GoToNextChapterAsync();
            return;
        }

        _currentSpreadIndex = next;
        ApplySpreadOffset(SurfaceRoot.ActualWidth, animate: true);
        ReportCurrentPagedPosition();
        ApplySpeechHighlight(_audiobookPlayback?.CurrentHighlight, animateFollow: false);
    }

    private void ApplySpreadOffset(double viewportWidth, bool animate)
    {
        double targetX = -_currentSpreadIndex * viewportWidth;
        if (PagedStripPanel.GetElementVisual() is not { } visual)
        {
            return;
        }

        NovelPageTransition transition =
            animate && ViewModel is not null
                ? ViewModel.SettingsVm.ActiveSettings.PageTransition
                : NovelPageTransition.None;

        switch (transition)
        {
            case NovelPageTransition.Slide:
            {
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                // 借助隐式 Translation 动画在合成线程中从当前渲染帧平滑过渡至新终点
                CompositionFactory.EnableStandardTranslation(visual, SlideDurationSeconds);
                PagedStripPanel.SetTranslation(new Vector3((float)targetX, 0f, 0f));
                break;
            }
            case NovelPageTransition.Fade:
            {
                StopPagedTranslation(visual);
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                PagedStripPanel.SetTranslation(new Vector3((float)targetX, 0f, 0f));
                ScalarKeyFrameAnimation fadeAnim = visual
                    .CreateScalarKeyFrameAnimation(nameof(Visual.Opacity))
                    .AddKeyFrame(0f, 0.25f)
                    .AddKeyFrame(1f, 1f, visual.Compositor.GetLinearEase())
                    .SetDuration(FadeDurationSeconds);
                visual.StartAnimation(fadeAnim);
                break;
            }
            default:
                StopPagedTranslation(visual);
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                PagedStripPanel.SetTranslation(new Vector3((float)targetX, 0f, 0f));
                break;
        }
    }

    private void ApplyChapterEntranceAnimation(double viewportWidth, int direction)
    {
        double targetX = -_currentSpreadIndex * viewportWidth;
        if (PagedStripPanel.GetElementVisual() is not { } visual)
        {
            return;
        }

        NovelPageTransition transition = ViewModel is not null
            ? ViewModel.SettingsVm.ActiveSettings.PageTransition
            : NovelPageTransition.None;

        switch (transition)
        {
            case NovelPageTransition.Slide:
            {
                StopPagedTranslation(visual);
                visual.StopAnimation(nameof(Visual.Opacity));
                visual.Opacity = 1f;
                // 先将基准值落到目标偏移，再播放显式入场位移动画（下一章从右进，上一章从左进）
                Vector3 start = new((float)(targetX + direction * viewportWidth), 0f, 0f);
                Vector3 target = new((float)targetX, 0f, 0f);
                PagedStripPanel.SetTranslation(target);
                Vector3KeyFrameAnimation slideAnim = visual
                    .CreateVector3KeyFrameAnimation(CompositionFactory.TRANSLATION)
                    .AddKeyFrame(0f, start)
                    .AddKeyFrame(1f, target, CubicBezierPoints.FluentDecelerate)
                    .SetDuration(SlideDurationSeconds);
                visual.StartAnimation(slideAnim);
                break;
            }
            case NovelPageTransition.Fade:
                ApplySpreadOffset(viewportWidth, animate: true);
                break;
            default:
                ApplySpreadOffset(viewportWidth, animate: false);
                break;
        }
    }

    private void ResetPagedVisual()
    {
        if (PagedStripPanel.GetElementVisual() is not { } visual)
        {
            return;
        }

        StopPagedTranslation(visual);
        visual.StopAnimation(nameof(Visual.Opacity));
        visual.Opacity = 1f;
        PagedStripPanel.SetTranslation(Vector3.Zero);
    }

    private static void StopPagedTranslation(Visual visual)
    {
        visual.Properties.SetImplicitAnimation(CompositionFactory.TRANSLATION, null);
        visual.StopAnimation(CompositionFactory.TRANSLATION);
    }

    private void ReportCurrentPagedPosition()
    {
        if (ViewModel is null || _currentDoc is null)
        {
            return;
        }

        double ratio = _totalSpreads <= 1 ? 0d : (double)_currentSpreadIndex / _totalSpreads;
        int paraIndex =
            _currentDoc.Paragraphs.Count > 0
                ? Math.Clamp(
                    (int)Math.Floor(ratio * _currentDoc.Paragraphs.Count),
                    0,
                    _currentDoc.Paragraphs.Count - 1
                )
                : 0;
        ViewModel.UpdatePagedPosition(_currentSpreadIndex, _totalSpreads, paraIndex, 0);
    }
}
