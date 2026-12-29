using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说下载与导出按钮（仿 DownloadButton，支持单章/全本/选章 JSON 下载、封面下载与 EPUB/TXT 导出）.
/// </summary>
internal sealed partial class NovelDownloadButton : UserControl
{
    private readonly INovelDownloadService _downloadService =
        Ioc.Default.GetRequiredService<INovelDownloadService>();
    private readonly INotificationService _notificationService =
        Ioc.Default.GetRequiredService<INotificationService>();

    public NovelInfoSectionViewModel? ViewModel
    {
        get => (NovelInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelInfoSectionViewModel),
        typeof(NovelDownloadButton),
        new PropertyMetadata(null)
    );

    public NovelDownloadButton()
    {
        InitializeComponent();
    }

    private void OnBtnClick(object sender, RoutedEventArgs e)
    {
        DownloadFlyout.Items.Clear();
        NovelDetails? details = ViewModel?.DownloadDetails;
        if (details is null)
        {
            return;
        }

        if (ViewModel?.CurrentDownloadChapter is { } currentChapter)
        {
            MenuFlyoutItem currentItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.NovelDownloadCurrentChapter,
            };
            currentItem.Click += async (_, _) =>
                await _downloadService.DownloadSingleChapterAsync(details, currentChapter);
            DownloadFlyout.Items.Add(currentItem);
        }

        if (details.Chapters.Count > 0)
        {
            MenuFlyoutItem allItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.NovelDownloadAllChapters,
            };
            allItem.Click += async (_, _) =>
                await _downloadService.DownloadChaptersAsync(details, details.Chapters);
            DownloadFlyout.Items.Add(allItem);

            MenuFlyoutItem selectItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.NovelDownloadSelectedChapters,
            };
            selectItem.Click += (_, _) =>
            {
                SelectionBox.Text = string.Empty;
                SelectionTip.IsOpen = true;
            };
            DownloadFlyout.Items.Add(selectItem);

            DownloadFlyout.Items.Add(new MenuFlyoutSeparator());

            MenuFlyoutItem epubItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.NovelExportEpub,
            };
            epubItem.Click += async (_, _) =>
                await _downloadService.ExportEpubAsync(details, details.Chapters);
            DownloadFlyout.Items.Add(epubItem);

            MenuFlyoutItem txtItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.NovelExportTxt,
            };
            txtItem.Click += async (_, _) =>
                await _downloadService.ExportTxtAsync(details, details.Chapters);
            DownloadFlyout.Items.Add(txtItem);
        }

        DownloadFlyout.Items.Add(new MenuFlyoutSeparator());

        MenuFlyoutItem coverItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.NovelDownloadCover,
        };
        coverItem.Click += async (_, _) => await _downloadService.DownloadCoverAsync(details);
        DownloadFlyout.Items.Add(coverItem);
    }

    private async void OnSelectionSubmitted(
        AutoSuggestBox sender,
        AutoSuggestBoxQuerySubmittedEventArgs args
    )
    {
        NovelDetails? details = ViewModel?.DownloadDetails;
        if (
            details is null
            || details.Chapters.Count == 0
            || string.IsNullOrWhiteSpace(args.QueryText)
        )
        {
            return;
        }

        SelectionTip.IsOpen = false;
        SelectionBox.Text = string.Empty;

        List<int> indices = ParseSelection(args.QueryText, details.Chapters.Count);
        if (indices.Count == 0)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.NovelInvalidChapterSelection,
                NotificationType.Warning
            );
            return;
        }

        List<NovelChapter> selected = [.. indices.Select(i => details.Chapters[i - 1])];
        if (selected.Count == 0)
        {
            _notificationService.ShowInAppNotification(
                Strings.Resources.NovelNoMatchingChapters,
                NotificationType.Warning
            );
            return;
        }

        await _downloadService.DownloadChaptersAsync(details, selected);
    }

    private static List<int> ParseSelection(string selection, int max)
    {
        if (max <= 0)
        {
            return [];
        }

        string trimmed = selection.Trim();
        if (trimmed.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            return [.. Enumerable.Range(1, max)];
        }

        if (trimmed.Equals("LAST", StringComparison.OrdinalIgnoreCase))
        {
            return [max];
        }

        HashSet<int> result = [];
        string[] parts = trimmed.Split([',', ' ', '，'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string p in parts)
        {
            if (p.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                return [.. Enumerable.Range(1, max)];
            }

            if (p.Equals("LAST", StringComparison.OrdinalIgnoreCase))
            {
                result.Add(max);
            }
            else if (p.Contains('-'))
            {
                string[] range = p.Split('-');
                if (
                    range.Length == 2
                    && int.TryParse(range[0], out int start)
                    && int.TryParse(range[1], out int end)
                )
                {
                    int low = Math.Max(1, Math.Min(start, end));
                    int high = Math.Min(max, Math.Max(start, end));
                    for (int i = low; i <= high; i++)
                    {
                        result.Add(i);
                    }
                }
            }
            else if (int.TryParse(p, out int num) && num >= 1 && num <= max)
            {
                result.Add(num);
            }
        }

        return [.. result.OrderBy(i => i)];
    }
}
