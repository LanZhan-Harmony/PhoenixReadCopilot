using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Download;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 下载按钮 (直接对接 IDownloadService，支持短剧、视频合集与短视频).
/// </summary>
internal sealed partial class DownloadButton : UserControl
{
    private readonly IVideoDownloadService _downloadService =
        Ioc.Default.GetRequiredService<IVideoDownloadService>();
    private readonly INotificationService _notificationService =
        Ioc.Default.GetRequiredService<INotificationService>();

    public VideoPlayerDownloadViewModel? ViewModel
    {
        get => (VideoPlayerDownloadViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerDownloadViewModel),
        typeof(DownloadButton),
        new PropertyMetadata(null)
    );

    public DownloadButton()
    {
        InitializeComponent();
    }

    private void InitializeDownloadFlyout()
    {
        DownloadFlyout.Items.Clear();
        if (ViewModel is null)
        {
            return;
        }

        bool isSingleShortVideo = ViewModel.CurrentMediaType == MediaType.ShortVideo;

        MenuFlyoutItem downloadCurrentItem = new()
        {
            MinWidth = ActualWidth,
            Text = isSingleShortVideo
                ? Strings.Resources.DownloadCurrentVideo
                : Strings.Resources.DownloadCurrentEpisode,
        };
        downloadCurrentItem.Click += async (_, _) => await DownloadCurrentPartAsync();
        DownloadFlyout.Items.Add(downloadCurrentItem);

        MenuFlyoutItem downloadDanmakuItem = new()
        {
            MinWidth = ActualWidth,
            Text = isSingleShortVideo
                ? Strings.Resources.DownloadCurrentVideoDanmaku
                : Strings.Resources.DownloadCurrentEpisodeDanmaku,
        };
        downloadDanmakuItem.Click += async (_, _) => await DownloadCurrentDanmakuAsync();
        DownloadFlyout.Items.Add(downloadDanmakuItem);

        if (
            ViewModel.CurrentMediaType is MediaType.Drama or MediaType.VideoAlbum
            && ViewModel.Parts is { Count: > 1 }
        )
        {
            DownloadFlyout.Items.Add(new MenuFlyoutSeparator());

            MenuFlyoutItem allPartsItem = new()
            {
                MinWidth = ActualWidth,
                Text =
                    ViewModel.CurrentMediaType == MediaType.Drama
                        ? Strings.Resources.DownloadAllParts
                        : Strings.Resources.DownloadAllVideos,
            };
            allPartsItem.Click += async (_, _) => await BatchDownloadAllPartsAsync();

            MenuFlyoutItem selectPartsItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.SelectPartsDownload,
            };
            selectPartsItem.Click += (_, _) => ShowPartsSelectionTip();

            MenuFlyoutItem batchDanmakuItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.BatchDownloadDanmaku,
            };
            batchDanmakuItem.Click += async (_, _) => await BatchDownloadAllDanmakuAsync();

            DownloadFlyout.Items.Add(allPartsItem);
            DownloadFlyout.Items.Add(selectPartsItem);
            DownloadFlyout.Items.Add(batchDanmakuItem);
        }

        DownloadFlyout.Items.Add(new MenuFlyoutSeparator());

        string coverText = ViewModel.CurrentMediaType switch
        {
            MediaType.Drama => Strings.Resources.DownloadCurrentDramaCover,
            MediaType.VideoAlbum => Strings.Resources.DownloadCurrentAlbumCover,
            _ => Strings.Resources.DownloadCurrentVideoCover,
        };
        MenuFlyoutItem downloadCoverItem = new() { MinWidth = ActualWidth, Text = coverText };
        downloadCoverItem.Click += async (_, _) => await DownloadCoverAsync();
        DownloadFlyout.Items.Add(downloadCoverItem);
    }

    private DownloadWorkInfo CreateWorkInfo() =>
        new(
            MediaType: ViewModel!.CurrentMediaType,
            MediaId: ViewModel.MediaId,
            Title: ViewModel.MediaTitle,
            Author: ViewModel.AuthorName,
            Description: ViewModel.Description,
            CoverUri: ViewModel.CoverUri,
            TotalItemCount: ViewModel.Parts?.Count ?? 1
        );

    private static DownloadEpisodeItem ToEpisodeItem(PlayerPartItem part, MediaType mediaType)
    {
        int number = mediaType == MediaType.ShortVideo ? 1 : part.Number;
        string title = string.IsNullOrWhiteSpace(part.Title)
            ? string.Format(Strings.Resources.EpisodeNumberFormat, number)
            : part.Title;
        return new DownloadEpisodeItem(
            Number: number,
            VideoId: part.VideoId,
            Title: title,
            DurationMs: (long)part.Duration.TotalMilliseconds
        );
    }

    private async Task DownloadCurrentPartAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        PlayerPartItem? part = ViewModel.CurrentPart ?? ViewModel.Parts?.FirstOrDefault();
        if (part is null || string.IsNullOrWhiteSpace(part.VideoId))
        {
            _notificationService.ShowSystemNotification(
                title: string.Format(Strings.Resources.DownloadTipFormat, ViewModel.MediaTitle)
                    .Trim(),
                message: Strings.Resources.FetchCurrentVideoInfoFailed
            );
            return;
        }

        await _downloadService.DownloadSingleVideoAsync(
            CreateWorkInfo(),
            ToEpisodeItem(part, ViewModel.CurrentMediaType)
        );
    }

    private async Task BatchDownloadAllPartsAsync()
    {
        if (ViewModel?.Parts is not { Count: > 0 })
        {
            return;
        }

        await BatchDownloadPartsAsync(ViewModel.Parts);
    }

    private async Task BatchDownloadPartsAsync(IReadOnlyList<PlayerPartItem> parts)
    {
        if (ViewModel is null || parts.Count == 0)
        {
            return;
        }

        List<DownloadEpisodeItem> items =
        [
            .. parts.Select(p => ToEpisodeItem(p, ViewModel.CurrentMediaType)),
        ];
        await _downloadService.BatchDownloadVideosAsync(CreateWorkInfo(), items);
    }

    private void ShowPartsSelectionTip()
    {
        SelectionBox.Text = string.Empty;
        SelectionTip.IsOpen = true;
    }

    private async void OnSelectionSubmitted(
        AutoSuggestBox sender,
        AutoSuggestBoxQuerySubmittedEventArgs args
    )
    {
        string text = args.QueryText;
        if (string.IsNullOrEmpty(text) || ViewModel?.Parts is not { Count: > 0 })
        {
            return;
        }

        SelectionTip.IsOpen = false;
        SelectionBox.Text = string.Empty;

        List<int> indices = ParseSelection(text, ViewModel.Parts.Count);
        if (indices.Count == 0)
        {
            _notificationService.ShowSystemNotification(
                title: string.Format(Strings.Resources.DownloadTipFormat, ViewModel.MediaTitle)
                    .Trim(),
                message: Strings.Resources.InvalidEpisodeSelectionFormatTip
            );
            return;
        }

        List<PlayerPartItem> selectedParts =
        [
            .. ViewModel.Parts.Where(e => indices.Contains(e.Number)),
        ];
        if (selectedParts.Count == 0)
        {
            _notificationService.ShowSystemNotification(
                title: string.Format(Strings.Resources.DownloadTipFormat, ViewModel.MediaTitle)
                    .Trim(),
                message: Strings.Resources.NoMatchingEpisodesFound
            );
            return;
        }

        await BatchDownloadPartsAsync(selectedParts);
    }

    private static List<int> ParseSelection(string selection, int max)
    {
        HashSet<int> result = [];
        string[] parts = selection.Split([',', ' ', '，'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string p in parts)
        {
            if (p.Contains('-'))
            {
                string[] range = p.Split('-');
                if (
                    range.Length == 2
                    && int.TryParse(range[0], out int start)
                    && int.TryParse(range[1], out int end)
                )
                {
                    for (int i = Math.Max(1, start); i <= Math.Min(max, end); i++)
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

    private async Task DownloadCoverAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        await _downloadService.DownloadCoverAsync(CreateWorkInfo());
    }

    private async Task DownloadCurrentDanmakuAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        PlayerPartItem? part = ViewModel.CurrentPart ?? ViewModel.Parts?.FirstOrDefault();
        if (part is null || string.IsNullOrWhiteSpace(part.VideoId))
        {
            _notificationService.ShowSystemNotification(
                title: string.Format(
                        Strings.Resources.DanmakuDownloadTipFormat,
                        ViewModel.MediaTitle
                    )
                    .Trim(),
                message: Strings.Resources.FetchCurrentVideoInfoFailed
            );
            return;
        }

        await _downloadService.DownloadSingleDanmakuAsync(
            CreateWorkInfo(),
            ToEpisodeItem(part, ViewModel.CurrentMediaType)
        );
    }

    private async Task BatchDownloadAllDanmakuAsync()
    {
        if (ViewModel?.Parts is not { Count: > 0 })
        {
            return;
        }

        List<DownloadEpisodeItem> items =
        [
            .. ViewModel.Parts.Select(p => ToEpisodeItem(p, ViewModel.CurrentMediaType)),
        ];
        await _downloadService.BatchDownloadDanmakuAsync(CreateWorkInfo(), items);
    }

    private void OnBtnClick(object sender, RoutedEventArgs e)
    {
        InitializeDownloadFlyout();
    }
}
