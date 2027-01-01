using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Novel;

internal sealed partial class NovelReaderBody
{
    private const int MaxMountedScrollChapters = 8;
    private const double ScrollAppendThreshold = 420d;
    private const double ScrollPrependThreshold = 260d;
    private const string ChapterDividerTag = "ChapterDivider";

    private readonly record struct ScrollChapterEntry(
        int ChapterIndex,
        NovelChapterDocument Document,
        StackPanel Container,
        RichTextBlock RichText,
        List<Paragraph> Paragraphs
    );

    private readonly List<ScrollChapterEntry> _scrollEntries = [];
    private bool _isAppendingScrollChapter;
    private bool _isPrependingScrollChapter;
    private bool _suppressScrollEdgeCheck;
    private bool _scrollViewportReady;
    private int _scrollGeneration;
    private CancellationTokenSource? _scrollAppendCts;
    private CancellationTokenSource? _scrollPrependCts;

    private void RenderScrollInitial(
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        double viewportWidth
    )
    {
        CancelScrollLoads();
        _scrollGeneration++;
        ScrollChaptersPanel.Children.Clear();
        _scrollEntries.Clear();
        _chapterParagraphElements.Clear();
        ScrollLoadingFooter.Visibility = Visibility.Collapsed;
        ScrollEndFooter.Visibility = Visibility.Collapsed;

        double hPad = Math.Clamp(settings.HorizontalPadding, 16, Math.Max(16, viewportWidth / 4));
        double contentWidth = Math.Max(
            200,
            Math.Min(settings.MaxColumnWidth + 120, viewportWidth - hPad * 2)
        );
        ScrollContentHost.Width = contentWidth;
        ScrollContentHost.Margin = new Thickness(
            hPad,
            settings.VerticalPadding,
            hPad,
            settings.VerticalPadding + BottomChromeReserve
        );

        int initialIdx = Math.Max(0, ViewModel?.CurrentChapterIndex ?? 0);
        ScrollChapterEntry entry = CreateScrollChapterEntry(
            initialIdx,
            doc,
            settings,
            showDivider: false
        );
        _scrollEntries.Add(entry);
        ScrollChaptersPanel.Children.Add(entry.Container);
        UpdateScrollEndFooterVisibility();

        int pendingParagraphIndex = _pendingParagraphIndex;
        int pendingCharOffset = _pendingCharOffset;
        bool openAtLastPage = false;
        double fallbackRatio = 0d;
        if (_hasPendingRestore)
        {
            if (_pendingOpenAtLastPage)
            {
                openAtLastPage = true;
                fallbackRatio = 1d;
            }
            else if (pendingParagraphIndex > 0 && doc.Paragraphs.Count > 0)
            {
                fallbackRatio = (double)pendingParagraphIndex / doc.Paragraphs.Count;
            }

            _hasPendingRestore = false;
            _pendingOpenAtLastPage = false;
        }

        int initialGeneration = _scrollGeneration;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (
                initialGeneration != _scrollGeneration
                || ViewModel?.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            )
            {
                return;
            }

            _suppressScrollEdgeCheck = true;
            try
            {
                ScrollViewport.UpdateLayout();
                double maxScroll = Math.Max(0d, ScrollViewport.ScrollableHeight);
                double offset = Math.Clamp(fallbackRatio, 0d, 1d) * maxScroll;
                if (openAtLastPage)
                {
                    offset = maxScroll;
                }
                else if (
                    pendingParagraphIndex > 0
                    && pendingParagraphIndex < entry.Paragraphs.Count
                )
                {
                    double? anchorY = TryGetScrollAnchorOffset(
                        entry,
                        pendingParagraphIndex,
                        pendingCharOffset
                    );
                    if (anchorY is { } y)
                    {
                        offset = Math.Clamp(y, 0d, maxScroll);
                    }
                }

                double resolvedRatio = maxScroll > 0d ? Math.Clamp(offset / maxScroll, 0d, 1d) : 0d;
                ScrollViewport.ChangeView(null, offset, null, disableAnimation: true);
                ViewModel?.UpdateScrollPosition(
                    resolvedRatio,
                    pendingParagraphIndex,
                    pendingCharOffset
                );
            }
            finally
            {
                _suppressScrollEdgeCheck = false;
                _scrollViewportReady = true;
            }

            ApplySpeechHighlight(_audiobookPlayback?.CurrentHighlight, animateFollow: false);

            // 若当前章短于视口，自动续接下一章
            if (ScrollViewport.ScrollableHeight < ScrollAppendThreshold)
            {
                _ = TryAppendNextScrollChapterAsync(initialGeneration);
            }
        });
    }

    private ScrollChapterEntry CreateScrollChapterEntry(
        int chapterIndex,
        NovelChapterDocument doc,
        NovelReaderSettings settings,
        bool showDivider
    )
    {
        StackPanel container = new() { Spacing = 16 };
        if (showDivider)
        {
            container.Children.Add(CreateScrollDivider());
        }

        List<Paragraph> paragraphs = [];
        RichTextBlock rtb = NovelRichTextBuilder.Build(
            doc,
            settings,
            recordedParagraphs: paragraphs,
            includeAuthorNote: false
        );
        ApplyThemeToRichTextBlock(rtb);
        container.Children.Add(rtb);

        if (!string.IsNullOrWhiteSpace(doc.AuthorNote))
        {
            Border noteBorder = new()
            {
                Padding = new Thickness(16, 12, 16, 12),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1),
                Background = Application.Current.Resources.TryGetValue(
                    "CardBackgroundFillColorDefaultBrush",
                    out object? bg
                )
                    ? bg as Brush
                    : null,
                BorderBrush = Application.Current.Resources.TryGetValue(
                    "CardStrokeColorDefaultBrush",
                    out object? stroke
                )
                    ? stroke as Brush
                    : null,
            };
            StackPanel noteStack = new() { Spacing = 6 };
            noteStack.Children.Add(
                new TextBlock
                {
                    Text = Strings.Resources.NovelAuthorNote,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Application.Current.Resources.TryGetValue(
                        "TextFillColorSecondaryBrush",
                        out object? fg1
                    )
                        ? fg1 as Brush
                        : null,
                }
            );
            noteStack.Children.Add(
                new TextBlock
                {
                    Text = doc.AuthorNote,
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 22,
                    Foreground = Application.Current.Resources.TryGetValue(
                        "TextFillColorSecondaryBrush",
                        out object? fg2
                    )
                        ? fg2 as Brush
                        : null,
                }
            );
            noteBorder.Child = noteStack;
            container.Children.Add(noteBorder);
        }

        return new ScrollChapterEntry(chapterIndex, doc, container, rtb, paragraphs);
    }

    private async Task TryAppendNextScrollChapterAsync(int generation)
    {
        if (
            ViewModel is null
            || _isAppendingScrollChapter
            || _scrollEntries.Count == 0
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
        )
        {
            return;
        }

        int nextIndex = _scrollEntries[^1].ChapterIndex + 1;
        if (nextIndex >= ViewModel.TotalChapterCount)
        {
            UpdateScrollEndFooterVisibility();
            return;
        }

        _isAppendingScrollChapter = true;
        ScrollLoadingFooter.Visibility = Visibility.Visible;
        ScrollEndFooter.Visibility = Visibility.Collapsed;
        _scrollAppendCts?.Cancel();
        _scrollAppendCts?.Dispose();
        _scrollAppendCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _scrollAppendCts.Token;

        try
        {
            (NovelChapterDocument Document, NovelChapter Meta)? fetched =
                await ViewModel.FetchChapterDocumentAsync(nextIndex, ct);
            if (
                fetched is null
                || ct.IsCancellationRequested
                || generation != _scrollGeneration
                || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            )
            {
                return;
            }

            NovelReaderSettings settings = ViewModel.SettingsVm.ActiveSettings;
            ScrollChapterEntry newEntry = CreateScrollChapterEntry(
                nextIndex,
                fetched.Value.Document,
                settings,
                showDivider: true
            );
            _scrollEntries.Add(newEntry);
            ScrollChaptersPanel.Children.Add(newEntry.Container);

            // 滑动窗口上限控制：超出时移除最旧章节并补偿滚动偏移避免视口跳动
            if (_scrollEntries.Count > MaxMountedScrollChapters)
            {
                _suppressScrollEdgeCheck = true;
                try
                {
                    double oldExtent = ScrollViewport.ExtentHeight;
                    double oldOffset = ScrollViewport.VerticalOffset;
                    _scrollEntries.RemoveAt(0);
                    ScrollChaptersPanel.Children.RemoveAt(0);
                    RemoveLeadingDivider(_scrollEntries[0]);
                    ScrollViewport.UpdateLayout();
                    double removedHeight = oldExtent - ScrollViewport.ExtentHeight;
                    if (removedHeight > 0)
                    {
                        ScrollViewport.ChangeView(
                            null,
                            Math.Max(0, oldOffset - removedHeight),
                            null,
                            disableAnimation: true
                        );
                    }
                }
                finally
                {
                    _suppressScrollEdgeCheck = false;
                }
            }

            UpdateScrollEndFooterVisibility();
            if (
                string.Equals(
                    newEntry.Document.ChapterId,
                    _audiobookPlayback?.CurrentHighlight?.ChapterId,
                    StringComparison.Ordinal
                )
            )
            {
                ApplySpeechHighlight(_audiobookPlayback?.CurrentHighlight, animateFollow: false);
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            // 网络波动时静默终止本轮续接，用户继续滚动时可再次触发
        }
        finally
        {
            if (generation == _scrollGeneration)
            {
                ScrollLoadingFooter.Visibility = Visibility.Collapsed;
                _isAppendingScrollChapter = false;
            }
        }
    }

    private async Task TryPrependPreviousScrollChapterAsync(int generation)
    {
        if (
            ViewModel is null
            || _isPrependingScrollChapter
            || _scrollEntries.Count == 0
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
        )
        {
            return;
        }

        int prevIndex = _scrollEntries[0].ChapterIndex - 1;
        if (prevIndex < 0)
        {
            return;
        }

        _isPrependingScrollChapter = true;
        _scrollPrependCts?.Cancel();
        _scrollPrependCts?.Dispose();
        _scrollPrependCts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        CancellationToken ct = _scrollPrependCts.Token;

        try
        {
            (NovelChapterDocument Document, NovelChapter Meta)? fetched =
                await ViewModel.FetchChapterDocumentAsync(prevIndex, ct);
            if (
                fetched is null
                || ct.IsCancellationRequested
                || generation != _scrollGeneration
                || _scrollEntries.Count == 0
                || _scrollEntries[0].ChapterIndex - 1 != prevIndex
                || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            )
            {
                return;
            }

            NovelReaderSettings settings = ViewModel.SettingsVm.ActiveSettings;
            _suppressScrollEdgeCheck = true;
            try
            {
                double oldExtent = ScrollViewport.ExtentHeight;
                double oldOffset = ScrollViewport.VerticalOffset;
                EnsureLeadingDivider(_scrollEntries[0]);
                ScrollChapterEntry newEntry = CreateScrollChapterEntry(
                    prevIndex,
                    fetched.Value.Document,
                    settings,
                    showDivider: false
                );
                _scrollEntries.Insert(0, newEntry);
                ScrollChaptersPanel.Children.Insert(0, newEntry.Container);
                ScrollViewport.UpdateLayout();
                double addedHeight = ScrollViewport.ExtentHeight - oldExtent;
                if (addedHeight > 0)
                {
                    ScrollViewport.ChangeView(
                        null,
                        oldOffset + addedHeight,
                        null,
                        disableAnimation: true
                    );
                }

                // 超出上限时移除底部最旧章节，不影响当前顶部滚动偏移
                if (_scrollEntries.Count > MaxMountedScrollChapters)
                {
                    _scrollEntries.RemoveAt(_scrollEntries.Count - 1);
                    ScrollChaptersPanel.Children.RemoveAt(ScrollChaptersPanel.Children.Count - 1);
                }

                UpdateScrollEndFooterVisibility();
                if (
                    string.Equals(
                        newEntry.Document.ChapterId,
                        _audiobookPlayback?.CurrentHighlight?.ChapterId,
                        StringComparison.Ordinal
                    )
                )
                {
                    ApplySpeechHighlight(
                        _audiobookPlayback?.CurrentHighlight,
                        animateFollow: false
                    );
                }
            }
            finally
            {
                _suppressScrollEdgeCheck = false;
            }
        }
        catch (OperationCanceledException) { }
        catch
        {
            // 网络波动时静默终止本轮前插，用户继续上滚时可再次触发
        }
        finally
        {
            if (generation == _scrollGeneration)
            {
                _isPrependingScrollChapter = false;
            }
        }
    }

    private static Border CreateScrollDivider() =>
        new()
        {
            Tag = ChapterDividerTag,
            Height = 1,
            Margin = new Thickness(0, 12, 0, 8),
            Background = Application.Current.Resources.TryGetValue(
                "DividerStrokeColorDefaultBrush",
                out object? divBrush
            )
                ? divBrush as Brush
                : null,
        };

    private static void EnsureLeadingDivider(ScrollChapterEntry entry)
    {
        if (
            entry.Container.Children.Count > 0
            && entry.Container.Children[0] is Border { Tag: ChapterDividerTag }
        )
        {
            return;
        }

        entry.Container.Children.Insert(0, CreateScrollDivider());
    }

    private static void RemoveLeadingDivider(ScrollChapterEntry entry)
    {
        if (
            entry.Container.Children.Count > 0
            && entry.Container.Children[0] is Border { Tag: ChapterDividerTag }
        )
        {
            entry.Container.Children.RemoveAt(0);
        }
    }

    private void UpdateScrollEndFooterVisibility()
    {
        bool atLast =
            ViewModel is not null
            && _scrollEntries.Count > 0
            && _scrollEntries[^1].ChapterIndex >= ViewModel.TotalChapterCount - 1;
        ScrollEndFooter.Visibility = atLast ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CancelScrollLoads()
    {
        _scrollAppendCts?.Cancel();
        _scrollAppendCts?.Dispose();
        _scrollAppendCts = null;
        _isAppendingScrollChapter = false;

        _scrollPrependCts?.Cancel();
        _scrollPrependCts?.Dispose();
        _scrollPrependCts = null;
        _isPrependingScrollChapter = false;

        _scrollViewportReady = false;
        _suppressScrollEdgeCheck = false;
    }

    private void OnScrollViewportViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (
            !_scrollViewportReady
            || _suppressScrollEdgeCheck
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            || _scrollEntries.Count == 0
        )
        {
            return;
        }

        UpdateActiveScrollChapterFromViewport();

        if (ScrollViewport.VerticalOffset <= ScrollPrependThreshold)
        {
            _ = TryPrependPreviousScrollChapterAsync(_scrollGeneration);
        }

        double remaining = ScrollViewport.ScrollableHeight - ScrollViewport.VerticalOffset;
        if (remaining <= ScrollAppendThreshold)
        {
            _ = TryAppendNextScrollChapterAsync(_scrollGeneration);
        }
    }

    private void UpdateActiveScrollChapterFromViewport()
    {
        if (ViewModel is null || _scrollEntries.Count == 0)
        {
            return;
        }

        ScrollChapterEntry active = _scrollEntries[0];
        double activeRatio = 0d;

        foreach (ScrollChapterEntry entry in _scrollEntries)
        {
            try
            {
                GeneralTransform t = entry.Container.TransformToVisual(ScrollViewport);
                Rect bounds = t.TransformBounds(
                    new Rect(0, 0, entry.Container.ActualWidth, entry.Container.ActualHeight)
                );
                if (bounds.Top <= 80 && bounds.Bottom > 40)
                {
                    active = entry;
                    activeRatio =
                        bounds.Height > 0
                            ? Math.Clamp((80 - bounds.Top) / bounds.Height, 0d, 1d)
                            : 0d;
                    break;
                }

                if (bounds.Top > 80)
                {
                    break;
                }

                active = entry;
                activeRatio = 1d;
            }
            catch { }
        }

        _currentDoc = active.Document;
        (int paraIdx, int charOffset) = ResolveScrollAnchor(active, activeRatio);
        ViewModel.UpdateActiveScrollChapter(
            active.ChapterIndex,
            active.Document,
            activeRatio,
            paraIdx,
            charOffset
        );
        ApplyBehaviorVisibility();
    }

    private double? TryGetScrollAnchorOffset(
        ScrollChapterEntry entry,
        int paragraphIndex,
        int charOffset
    )
    {
        try
        {
            int idx = Math.Clamp(paragraphIndex, 0, entry.Paragraphs.Count - 1);
            TextPointer ptr =
                charOffset > 0
                    ? ResolveCharacterPointer(entry.Paragraphs[idx], charOffset)
                    : entry.Paragraphs[idx].ContentStart;
            Rect rect = ptr.GetCharacterRect(LogicalDirection.Forward);
            if (rect.IsEmpty)
            {
                return null;
            }

            GeneralTransform transform = entry.RichText.TransformToVisual(ScrollViewport);
            Rect rel = transform.TransformBounds(rect);
            return ScrollViewport.VerticalOffset + rel.Top - 16d;
        }
        catch
        {
            return null;
        }
    }

    private (int ParagraphIndex, int CharOffset) ResolveScrollAnchor(
        ScrollChapterEntry entry,
        double fallbackRatio
    )
    {
        int count = Math.Min(entry.Paragraphs.Count, entry.Document.Paragraphs.Count);
        if (count == 0)
        {
            return (0, 0);
        }

        const double AnchorY = 24d;
        try
        {
            GeneralTransform transform = entry.RichText.TransformToVisual(ScrollViewport);
            int lo = 0;
            int hi = count - 1;
            int candidate = -1;
            while (lo <= hi)
            {
                int mid = lo + (hi - lo) / 2;
                int len = entry.Document.Paragraphs[mid].Text.Length;
                TextPointer endPtr =
                    len > 0
                        ? ResolveCharacterPointer(entry.Paragraphs[mid], len - 1)
                        : entry.Paragraphs[mid].ContentStart;
                Rect endRect = endPtr.GetCharacterRect(LogicalDirection.Forward);
                if (endRect.IsEmpty)
                {
                    candidate = -1;
                    break;
                }

                Rect relEnd = transform.TransformBounds(endRect);
                if (relEnd.Bottom >= AnchorY)
                {
                    candidate = mid;
                    hi = mid - 1;
                }
                else
                {
                    lo = mid + 1;
                }
            }

            if (candidate >= 0)
            {
                Paragraph para = entry.Paragraphs[candidate];
                Rect startRect = para.ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (!startRect.IsEmpty)
                {
                    Rect relStart = transform.TransformBounds(startRect);
                    int textLen = entry.Document.Paragraphs[candidate].Text.Length;
                    if (relStart.Top < AnchorY - 4d && textLen > 1)
                    {
                        int cLo = 0;
                        int cHi = textLen - 1;
                        int bestOffset = 0;
                        while (cLo <= cHi)
                        {
                            int cMid = cLo + (cHi - cLo) / 2;
                            Rect r = ResolveCharacterPointer(para, cMid)
                                .GetCharacterRect(LogicalDirection.Forward);
                            if (r.IsEmpty)
                            {
                                break;
                            }

                            if (transform.TransformBounds(r).Bottom >= AnchorY)
                            {
                                bestOffset = cMid;
                                cHi = cMid - 1;
                            }
                            else
                            {
                                cLo = cMid + 1;
                            }
                        }

                        return (candidate, bestOffset);
                    }
                }

                return (candidate, 0);
            }
        }
        catch { }

        int fallbackIdx = Math.Clamp((int)Math.Floor(fallbackRatio * count), 0, count - 1);
        return (fallbackIdx, 0);
    }

    private void OnScrollViewportPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (
            !_scrollViewportReady
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Scroll
            || e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Control)
        )
        {
            return;
        }

        int delta = e.GetCurrentPoint(ScrollViewport).Properties.MouseWheelDelta;
        if (delta > 0 && ScrollViewport.VerticalOffset <= 1)
        {
            _ = TryPrependPreviousScrollChapterAsync(_scrollGeneration);
        }
        else if (delta < 0 && ScrollViewport.ScrollableHeight - ScrollViewport.VerticalOffset <= 1)
        {
            _ = TryAppendNextScrollChapterAsync(_scrollGeneration);
        }
    }
}
