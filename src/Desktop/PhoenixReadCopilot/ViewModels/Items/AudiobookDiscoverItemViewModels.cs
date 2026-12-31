using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Windows;
using Resources = PhoenixReadCopilot.Strings.Resources;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 听书发现页卡片视图模型.
/// </summary>
internal sealed partial class AudiobookDiscoverItemViewModel(Audiobook audiobook) : ViewModelBase
{
    public Audiobook Data { get; } = audiobook;
    public string Id => Data.Id;
    public string Title => Data.Title;
    public Uri? CoverUri { get; } = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
    public string AuthorName => Data.Author.Name;
    public double Score => Data.Score;
    public string Tag =>
        !string.IsNullOrWhiteSpace(Data.Category)
            ? Data.Category
            : (Data.Tags.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? string.Empty);
    public string BadgeText =>
        HistoryProgressFormatter.FormatBookStatusBadge(
            Data.ChapterCount,
            Data.StatusText,
            isComic: false,
            fallback: Resources.Audiobook
        );

    [RelayCommand]
    private void Open()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(Data)
            );
        }
    }

    [RelayCommand]
    private void ListenIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(Data, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Data.Id))
        {
            StandaloneWindow.OpenAudiobook(AudiobookNavigationArgs.FromAudiobook(Data));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Data,
            ViewLaterType.Audiobook,
            Ioc.Default.GetRequiredService<ILogger<AudiobookDiscoverItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Id, Title, CoverUri, PinType.Audiobook);
}
