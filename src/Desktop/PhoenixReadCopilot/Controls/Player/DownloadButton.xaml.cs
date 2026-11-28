using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Player;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Player;

/// <summary>
/// 下载按钮 (直接对接 IDownloadService，支持短剧、视频合集与短视频).
/// </summary>
internal sealed partial class DownloadButton : UserControl
{
    private readonly IDownloadService _downloadService =
        Ioc.Default.GetRequiredService<IDownloadService>();
    private readonly INotificationService _notificationService =
        Ioc.Default.GetRequiredService<INotificationService>();

    public VideoPlayerPageViewModel? ViewModel
    {
        get => (VideoPlayerPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(VideoPlayerPageViewModel),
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

        if (ViewModel.Formats is { Count: > 0 })
        {
            MenuFlyoutSeparator? formatHeader =
                MenuFlyoutItemHeader.LoadContent() as MenuFlyoutSeparator;
            if (formatHeader is not null)
            {
                formatHeader.Tag = Strings.Resources.Quality;
                DownloadFlyout.Items.Add(formatHeader);
            }

            foreach (PlayerFormatItemViewModel formatItem in ViewModel.Formats)
            {
                PlayerFormatInformation info = formatItem.Data;
                MenuFlyoutItem menuItem = new() { Text = info.Description, MinWidth = ActualWidth };
                menuItem.Click += async (_, _) => await DownloadCurrentPartAsync(info);
                DownloadFlyout.Items.Add(menuItem);
            }
        }

        if (ViewModel.Parts is { Count: > 1 })
        {
            DownloadFlyout.Items.Add(new MenuFlyoutSeparator());
            MenuFlyoutSeparator? partHeader =
                MenuFlyoutItemHeader.LoadContent() as MenuFlyoutSeparator;
            if (partHeader is not null)
            {
                partHeader.Tag = Strings.Resources.BatchDownload;
                DownloadFlyout.Items.Add(partHeader);
            }

            MenuFlyoutItem allPartsItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.DownloadAllParts,
            };
            allPartsItem.Click += async (_, _) => await BatchDownloadAllPartsAsync();

            MenuFlyoutItem selectPartsItem = new()
            {
                MinWidth = ActualWidth,
                Text = Strings.Resources.SelectPartsDownload,
            };
            selectPartsItem.Click += (_, _) => ShowPartsSelectionTip();

            DownloadFlyout.Items.Add(allPartsItem);
            DownloadFlyout.Items.Add(selectPartsItem);
        }

        DownloadFlyout.Items.Add(new MenuFlyoutSeparator());
        MenuFlyoutSeparator? extraHeader =
            MenuFlyoutItemHeader.LoadContent() as MenuFlyoutSeparator;
        if (extraHeader is not null)
        {
            extraHeader.Tag = Strings.Resources.Extra;
            DownloadFlyout.Items.Add(extraHeader);
        }

        MenuFlyoutItem downloadCoverItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.DownloadCover,
        };
        downloadCoverItem.Click += async (_, _) => await DownloadCoverAsync();

        MenuFlyoutItem downloadDanmakuItem = new()
        {
            MinWidth = ActualWidth,
            Text = Strings.Resources.DownloadDanmaku,
        };
        downloadDanmakuItem.Click += async (_, _) => await DownloadDanmakuAsync();

        DownloadFlyout.Items.Add(downloadCoverItem);
        DownloadFlyout.Items.Add(downloadDanmakuItem);
    }

    private async Task DownloadCurrentPartAsync(PlayerFormatInformation? format)
    {
        if (ViewModel is null)
        {
            return;
        }

        PlayerPartItem? part = ViewModel.CurrentPart ?? ViewModel.Parts?.FirstOrDefault();
        if (part is null || string.IsNullOrWhiteSpace(part.VideoId))
        {
            _notificationService.ShowSystemNotification(
                title: $"下载提示 {ViewModel.DramaTitle}".Trim(),
                message: "未能获取当前视频信息"
            );
            return;
        }

        if (ViewModel.CurrentMediaType == MediaType.Drama)
        {
            string epTitle = string.IsNullOrWhiteSpace(part.Title)
                ? $"第{part.Number}集"
                : part.Title;
            await _downloadService.DownloadSingleEpisodeAsync(
                dramaId: ViewModel.DramaId,
                videoId: part.VideoId,
                episodeNumber: part.Number,
                episodeTitle: epTitle,
                dramaTitle: ViewModel.DramaTitle,
                preferFormat: format
            );
        }
        else
        {
            await _downloadService.DownloadShortVideoAsync(
                videoId: part.VideoId,
                index: ViewModel.CurrentMediaType == MediaType.VideoAlbum ? part.Number : 1,
                title: part.Title,
                folderTitle: ViewModel.DramaTitle,
                preferFormat: format
            );
        }
    }

    private async Task BatchDownloadAllPartsAsync()
    {
        if (ViewModel is null || ViewModel.Parts is not { Count: > 0 })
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

        if (ViewModel.CurrentMediaType == MediaType.Drama && ViewModel.Episodes is not null)
        {
            List<Episode> episodes = [.. parts.Select(p => p.Episode).OfType<Episode>()];
            await _downloadService.BatchDownloadEpisodesAsync(
                dramaId: ViewModel.DramaId,
                dramaTitle: ViewModel.DramaTitle,
                episodes: episodes
            );
            return;
        }

        foreach (PlayerPartItem part in parts)
        {
            await _downloadService.DownloadShortVideoAsync(
                videoId: part.VideoId,
                index: part.Number,
                title: part.Title,
                folderTitle: ViewModel.DramaTitle
            );
        }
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
        if (
            string.IsNullOrEmpty(text)
            || ViewModel is null
            || ViewModel.Parts is not { Count: > 0 }
        )
        {
            return;
        }

        SelectionTip.IsOpen = false;
        SelectionBox.Text = string.Empty;

        List<int> indices = ParseSelection(text, ViewModel.Parts.Count);
        if (indices.Count == 0)
        {
            _notificationService.ShowSystemNotification(
                title: $"下载提示 {ViewModel.DramaTitle}".Trim(),
                message: "分集选择格式不正确，例如: 1-5 或 1,3,5"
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
                title: $"下载提示 {ViewModel.DramaTitle}".Trim(),
                message: "未匹配到指定的分集序号"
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

        await _downloadService.DownloadCoverAsync(ViewModel.CoverUrl, ViewModel.DramaTitle);
    }

    private async Task DownloadDanmakuAsync()
    {
        if (ViewModel is null)
        {
            return;
        }

        PlayerPartItem? part = ViewModel.CurrentPart ?? ViewModel.Parts?.FirstOrDefault();
        if (part is null || string.IsNullOrWhiteSpace(part.VideoId))
        {
            _notificationService.ShowSystemNotification(
                title: $"弹幕下载提示 {ViewModel.DramaTitle}".Trim(),
                message: "未能获取当前视频信息"
            );
            return;
        }

        if (ViewModel.CurrentMediaType == MediaType.Drama)
        {
            await _downloadService.DownloadDanmakuAsync(
                dramaId: ViewModel.DramaId,
                videoId: part.VideoId,
                episodeNumber: part.Number,
                dramaTitle: ViewModel.DramaTitle
            );
        }
        else
        {
            await _downloadService.DownloadShortVideoDanmakuAsync(
                videoId: part.VideoId,
                index: part.Number,
                folderTitle: ViewModel.DramaTitle
            );
        }
    }

    private void OnBtnClick(object sender, RoutedEventArgs e)
    {
        InitializeDownloadFlyout();
    }
}
