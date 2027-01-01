using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Pages.Overlay;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;

namespace PhoenixReadCopilot.ViewModels.Items;

/// <summary>
/// 有声听书目录章节列表项视图模型.
/// </summary>
internal sealed partial class AudiobookChapterItemViewModel : ObservableObject
{
    private readonly Action<AudiobookChapterItemViewModel> _onSelect;

    public AudiobookChapter Chapter { get; }
    public int ChapterIndex { get; }
    public int ChapterNumber => Chapter.ChapterNumber;
    public string Title { get; }
    public string VolumeName => Chapter.VolumeName;
    public bool HasVolumeName => !string.IsNullOrWhiteSpace(Chapter.VolumeName);

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial bool IsDownloaded { get; set; }

    public AudiobookChapterItemViewModel(
        AudiobookChapter chapter,
        int chapterIndex,
        Action<AudiobookChapterItemViewModel> onSelect
    )
    {
        Chapter = chapter;
        ChapterIndex = chapterIndex;
        _onSelect = onSelect;
        Title = NovelContentParser.FormatChapterDisplayTitle(chapter.ChapterNumber, chapter.Title);
    }

    [RelayCommand]
    private void Select() => _onSelect(this);
}

/// <summary>
/// 有声听书音色列表项视图模型.
/// </summary>
internal sealed partial class AudiobookToneItemViewModel : ObservableObject
{
    private readonly Action<AudiobookToneItemViewModel> _onSelect;

    public AudiobookToneOption Option { get; }
    public int ToneId => Option.ToneId;
    public string Title => Option.Title;
    public string Subtitle => Option.Subtitle;
    public bool IsHuman => Option.IsHuman;
    public bool IsUpgraded => Option.IsUpgraded;
    public long DurationMs => Option.DurationMs;
    public Uri? IconUri { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public AudiobookToneItemViewModel(
        AudiobookToneOption option,
        Action<AudiobookToneItemViewModel> onSelect
    )
    {
        Option = option;
        _onSelect = onSelect;
        IconUri = UriHelper.TryCreateAbsolute(option.IconUrl);
    }

    [RelayCommand]
    private void Select() => _onSelect(this);
}

/// <summary>
/// 有声听书推荐 / 主播其他书籍卡片视图模型.
/// </summary>
internal sealed partial class AudiobookRelatedCardItemViewModel : ObservableObject
{
    private readonly Action<AudiobookRelatedCardItemViewModel> _onOpen;

    public Audiobook Audiobook { get; }
    public string Title => Audiobook.Title;
    public string AuthorName => Audiobook.Author.Name;
    public double Score => Audiobook.Score;
    public Uri? CoverUri { get; }
    public string BadgeText { get; }

    public AudiobookRelatedCardItemViewModel(
        Audiobook audiobook,
        Action<AudiobookRelatedCardItemViewModel> onOpen
    )
    {
        Audiobook = audiobook;
        _onOpen = onOpen;
        CoverUri = UriHelper.TryCreateAbsolute(audiobook.CoverUrl);
        BadgeText = HistoryProgressFormatter.FormatBookCountBadge(
            audiobook.ChapterCount,
            audiobook.StatusText,
            isComic: false,
            fallback: Resources.Audiobook
        );
    }

    [RelayCommand]
    private void Open() => _onOpen(this);

    [RelayCommand]
    private void ListenIncognito()
    {
        if (!string.IsNullOrWhiteSpace(Audiobook.Id))
        {
            ItemServices.Navigation.NavigateToOver(
                typeof(AudiobookPage),
                AudiobookNavigationArgs.FromAudiobook(Audiobook, isIncognito: true)
            );
        }
    }

    [RelayCommand]
    private void OpenInNewWindow()
    {
        if (!string.IsNullOrWhiteSpace(Audiobook.Id))
        {
            StandaloneWindow.OpenAudiobook(AudiobookNavigationArgs.FromAudiobook(Audiobook));
        }
    }

    [RelayCommand]
    private Task AddToViewLaterAsync() =>
        ItemServices.AddToViewLaterAsync(
            Audiobook,
            ViewLaterType.Audiobook,
            Ioc.Default.GetRequiredService<ILogger<AudiobookRelatedCardItemViewModel>>()
        );

    [RelayCommand]
    private void Pin() => ItemServices.PinItem(Audiobook.Id, Title, CoverUri, PinType.Audiobook);
}
