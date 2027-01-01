using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using Windows.Foundation;
using Windows.UI;

namespace PhoenixReadCopilot.Controls.Novel;

internal sealed partial class NovelReaderBody
{
    private readonly TextHighlighter _speechHighlighter = new();
    private IAudiobookPlaybackService? _audiobookPlayback;
    private RichTextBlock? _highlightedRtb;
    private bool _speechAttached;
    private (string ChapterId, int TimepointIndex)? _lastFollowedSpeechKey;

    private void AttachSpeechService()
    {
        _audiobookPlayback ??= Ioc.Default.GetService<IAudiobookPlaybackService>();
        if (_audiobookPlayback is not null && !_speechAttached)
        {
            _speechAttached = true;
            _audiobookPlayback.HighlightChanged += OnSpeechHighlightChanged;
            _audiobookPlayback.SessionClosed += OnSpeechSessionClosed;
        }

        UpdateSpeechHighlighterBrush();
        ApplySpeechHighlight(_audiobookPlayback?.CurrentHighlight);
    }

    private void DetachSpeechService()
    {
        if (_audiobookPlayback is not null && _speechAttached)
        {
            _speechAttached = false;
            _audiobookPlayback.HighlightChanged -= OnSpeechHighlightChanged;
            _audiobookPlayback.SessionClosed -= OnSpeechSessionClosed;
        }

        ClearSpeechHighlight();
        _lastFollowedSpeechKey = null;
    }

    private void OnSpeechHighlightChanged(object? sender, AudiobookHighlightState? state) =>
        ApplySpeechHighlight(state, animateFollow: true);

    private void OnSpeechSessionClosed(object? sender, EventArgs e)
    {
        _lastFollowedSpeechKey = null;
        ClearSpeechHighlight();
    }

    private void UpdateSpeechHighlighterBrush()
    {
        bool isDark = ActualTheme == ElementTheme.Dark;
        Color accent = isDark ? Color.FromArgb(92, 96, 205, 255) : Color.FromArgb(72, 0, 120, 212);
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

        _speechHighlighter.Background = new SolidColorBrush(accent);
    }

    private void ClearSpeechHighlight()
    {
        _highlightedRtb?.TextHighlighters.Remove(_speechHighlighter);
        _highlightedRtb = null;

        _speechHighlighter.Ranges.Clear();
    }

    private void ApplySpeechHighlight(AudiobookHighlightState? state, bool animateFollow = true)
    {
        ClearSpeechHighlight();
        if (state is null || !state.HasTimepoints || ViewModel is null)
        {
            return;
        }

        string novelId = ViewModel.NovelId;
        if (
            string.IsNullOrWhiteSpace(novelId)
            || (
                !string.Equals(state.SourceNovelId, novelId, StringComparison.Ordinal)
                && !string.Equals(state.PlaybackBookId, novelId, StringComparison.Ordinal)
                && !string.Equals(state.SourceAudiobookId, novelId, StringComparison.Ordinal)
            )
        )
        {
            return;
        }

        bool isScrollMode = ViewModel.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Scroll;
        RichTextBlock? targetRtb = null;
        NovelChapterDocument? targetDoc = null;
        if (isScrollMode)
        {
            foreach (ScrollChapterEntry entry in _scrollEntries)
            {
                if (
                    string.Equals(
                        entry.Document.ChapterId,
                        state.ChapterId,
                        StringComparison.Ordinal
                    )
                )
                {
                    targetRtb = entry.RichText;
                    targetDoc = entry.Document;
                    break;
                }
            }
        }
        else if (
            _currentDoc is not null
            && string.Equals(_currentDoc.ChapterId, state.ChapterId, StringComparison.Ordinal)
            && _pagedColumns.Count > 0
            && _pagedColumns[0] is RichTextBlock pagedMaster
        )
        {
            targetRtb = pagedMaster;
            targetDoc = _currentDoc;
        }

        if (targetRtb is null || targetDoc is null)
        {
            return;
        }

        // WinUI 3 RichTextBlock.TextHighlighters 的 StartIndex 按纯字符连续累计，不为 Paragraph 边界额外计 1
        const int blockBreakLength = 0;
        bool hasTitle = !string.IsNullOrWhiteSpace(targetDoc.Title);
        int cursor = 0;
        int startIndex = -1;
        int length = 0;
        int matchedListIndex = -1;
        int matchedLocalStart = 0;

        if (hasTitle)
        {
            if (state.IsTitle)
            {
                startIndex = 0;
                length = targetDoc.Title.Length;
            }
            else
            {
                cursor += targetDoc.Title.Length + blockBreakLength;
            }
        }

        if (startIndex < 0 && !state.IsTitle)
        {
            for (int i = 0; i < targetDoc.Paragraphs.Count; i++)
            {
                NovelParagraph p = targetDoc.Paragraphs[i];
                bool match = state.UseZeroBasedBodyIndex
                    ? p.Index == state.StartParagraphIndex
                    : (
                        p.RawIndex == state.StartParagraphIndex
                        || (
                            state.StartParagraphIndex == p.Index
                            && targetDoc.Paragraphs.All(x =>
                                x.RawIndex != state.StartParagraphIndex
                            )
                        )
                    );
                if (match)
                {
                    int localStart = Math.Clamp(state.StartParagraphOffset, 0, p.Text.Length);
                    int localEnd =
                        state.EndParagraphIndex == state.StartParagraphIndex
                        && state.EndParagraphOffset > localStart
                            ? Math.Clamp(state.EndParagraphOffset, localStart, p.Text.Length)
                            : p.Text.Length;
                    startIndex = cursor + localStart;
                    length = Math.Max(1, localEnd - localStart);
                    matchedListIndex = i;
                    matchedLocalStart = localStart;
                    break;
                }

                cursor += p.Text.Length + blockBreakLength;
            }
        }

        if (startIndex < 0 || length <= 0)
        {
            return;
        }

        _speechHighlighter.Ranges.Clear();
        _speechHighlighter.Ranges.Add(new TextRange(startIndex, length));
        targetRtb.TextHighlighters.Add(_speechHighlighter);
        _highlightedRtb = targetRtb;

        Paragraph? targetPara = ResolveTargetParagraph(
            targetRtb,
            isScrollMode,
            hasTitle,
            state.IsTitle,
            matchedListIndex
        );
        (string ChapterId, int TimepointIndex) followKey = (state.ChapterId, state.TimepointIndex);
        if (_lastFollowedSpeechKey != followKey && targetPara is not null)
        {
            bool followed = FollowSpeechHighlight(
                targetRtb,
                targetDoc,
                targetPara,
                isScrollMode,
                state.IsTitle,
                matchedListIndex,
                matchedLocalStart,
                animateFollow
            );
            if (followed)
            {
                _lastFollowedSpeechKey = followKey;
            }
        }
    }

    private Paragraph? ResolveTargetParagraph(
        RichTextBlock targetRtb,
        bool isScrollMode,
        bool hasTitle,
        bool isTitle,
        int matchedListIndex
    )
    {
        if (isTitle)
        {
            return targetRtb.Blocks.Count > 0 ? targetRtb.Blocks[0] as Paragraph : null;
        }

        if (matchedListIndex < 0)
        {
            return null;
        }

        if (!isScrollMode)
        {
            return matchedListIndex < _chapterParagraphElements.Count
                ? _chapterParagraphElements[matchedListIndex]
                : null;
        }

        int blockIndex = (hasTitle ? 1 : 0) + matchedListIndex;
        return blockIndex < targetRtb.Blocks.Count
            ? targetRtb.Blocks[blockIndex] as Paragraph
            : null;
    }

    private static TextPointer ResolveCharacterPointer(Paragraph para, int localOffset)
    {
        if (localOffset <= 0 || para.Inlines.Count == 0)
        {
            return para.ContentStart;
        }

        int remaining = localOffset;
        foreach (Inline inline in para.Inlines)
        {
            if (inline is Run run)
            {
                int len = run.Text?.Length ?? 0;
                if (remaining < len)
                {
                    return run.ContentStart.GetPositionAtOffset(remaining, LogicalDirection.Forward)
                        ?? run.ContentStart;
                }

                remaining -= len;
            }
        }

        return para.ContentEnd;
    }

    private bool FollowSpeechHighlight(
        RichTextBlock targetRtb,
        NovelChapterDocument targetDoc,
        Paragraph targetPara,
        bool isScrollMode,
        bool isTitle,
        int matchedListIndex,
        int localStart,
        bool animateFollow
    )
    {
        if (isScrollMode)
        {
            if (!_scrollViewportReady || ScrollViewport.ViewportHeight <= 0)
            {
                return false;
            }

            TextPointer ptr = ResolveCharacterPointer(targetPara, localStart);
            Rect charRect = ptr.GetCharacterRect(LogicalDirection.Forward);
            if (charRect.IsEmpty)
            {
                ptr = targetPara.ContentStart;
                charRect = ptr.GetCharacterRect(LogicalDirection.Forward);
            }

            if (charRect.IsEmpty)
            {
                return false;
            }

            FrameworkElement origin = ptr.VisualParent ?? targetRtb;
            try
            {
                GeneralTransform t = origin.TransformToVisual(ScrollViewport);
                Rect rel = t.TransformBounds(charRect);
                double vh = ScrollViewport.ViewportHeight;
                if (rel.Top < vh * 0.12 || rel.Bottom > vh * 0.78)
                {
                    double desired = Math.Clamp(
                        ScrollViewport.VerticalOffset + rel.Top - vh * 0.35,
                        0d,
                        ScrollViewport.ScrollableHeight
                    );
                    ScrollViewport.ChangeView(
                        null,
                        desired,
                        null,
                        disableAnimation: !animateFollow
                    );
                }
            }
            catch
            {
                return false;
            }

            return true;
        }

        if (SurfaceRoot.ActualWidth <= 0 || _totalSpreads <= 0)
        {
            return false;
        }

        int targetSpread;
        if (isTitle)
        {
            targetSpread = 0;
        }
        else
        {
            TextPointer ptr = ResolveCharacterPointer(targetPara, localStart);
            int resolvedColumn = ResolveColumnForPointer(ptr);
            targetSpread =
                resolvedColumn >= 0
                    ? Math.Clamp(
                        resolvedColumn / Math.Max(1, _currentColumnCount),
                        0,
                        _totalSpreads - 1
                    )
                    : EstimateSpreadForParagraph(
                        targetDoc,
                        Math.Max(0, matchedListIndex),
                        localStart,
                        _currentColumnCount
                    );
        }

        if (targetSpread != _currentSpreadIndex)
        {
            _currentSpreadIndex = targetSpread;
            ApplySpreadOffset(SurfaceRoot.ActualWidth, animate: animateFollow);
            ReportCurrentPagedPosition();
        }

        return true;
    }
}
