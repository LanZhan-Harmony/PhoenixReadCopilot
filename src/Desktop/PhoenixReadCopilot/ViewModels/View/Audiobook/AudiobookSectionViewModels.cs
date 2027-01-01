using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 有声听书右侧栏标签页基类.
/// </summary>
internal abstract partial class AudiobookSectionViewModelBase(
    AudiobookSectionType sectionType,
    string title
) : ObservableObject
{
    public AudiobookSectionType SectionType { get; } = sectionType;
    public string Title { get; } = title;
}

/// <summary>
/// 有声听书目录标签页视图模型.
/// </summary>
internal sealed partial class AudiobookCatalogSectionViewModel(
    Action<AudiobookChapterItemViewModel> onSelectChapter,
    Action onLocateCurrent
) : AudiobookSectionViewModelBase(AudiobookSectionType.Catalog, Resources.AudiobookTabCatalog)
{
    private readonly Action<AudiobookChapterItemViewModel> _onSelectChapter = onSelectChapter;
    private readonly Action _onLocateCurrent = onLocateCurrent;
    private IReadOnlyList<AudiobookChapter> _rawChapters = [];
    private HashSet<string> _downloadedIds = [with(StringComparer.Ordinal)];
    private string _currentChapterId = string.Empty;

    public static List<bool> SortOptions { get; } = [false, true];

    [ObservableProperty]
    public partial ObservableCollection<AudiobookChapterItemViewModel> Items { get; set; } = [];

    [ObservableProperty]
    public partial bool IsDescending { get; set; }

    [ObservableProperty]
    public partial int TotalCount { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public event EventHandler<int>? LocateRequested;

    partial void OnIsDescendingChanged(bool value) => RebuildItems();

    public void SetChapters(
        IReadOnlyList<AudiobookChapter> chapters,
        string currentChapterId,
        HashSet<string>? downloadedIds = null
    )
    {
        _rawChapters = chapters;
        _currentChapterId = currentChapterId;
        _downloadedIds = downloadedIds ?? [with(StringComparer.Ordinal)];
        TotalCount = chapters.Count;
        RebuildItems();
    }

    public void UpdateCurrentChapter(string chapterId)
    {
        _currentChapterId = chapterId;
        foreach (AudiobookChapterItemViewModel item in Items)
        {
            item.IsCurrent = string.Equals(item.Chapter.Id, chapterId, StringComparison.Ordinal);
        }
    }

    [RelayCommand]
    private void LocateCurrent()
    {
        for (int i = 0; i < Items.Count; i++)
        {
            if (Items[i].IsCurrent)
            {
                LocateRequested?.Invoke(this, i);
                break;
            }
        }

        _onLocateCurrent();
    }

    private void RebuildItems()
    {
        List<AudiobookChapterItemViewModel> list = [with(_rawChapters.Count)];
        if (IsDescending)
        {
            for (int i = _rawChapters.Count - 1; i >= 0; i--)
            {
                AudiobookChapter ch = _rawChapters[i];
                list.Add(CreateItem(ch, i));
            }
        }
        else
        {
            for (int i = 0; i < _rawChapters.Count; i++)
            {
                AudiobookChapter ch = _rawChapters[i];
                list.Add(CreateItem(ch, i));
            }
        }

        Items = [with(list)];
        IsEmpty = Items.Count == 0;
    }

    private AudiobookChapterItemViewModel CreateItem(AudiobookChapter ch, int idx) =>
        new(ch, idx, _onSelectChapter)
        {
            IsCurrent = string.Equals(ch.Id, _currentChapterId, StringComparison.Ordinal),
            IsDownloaded = _downloadedIds.Contains(ch.Id),
        };
}

/// <summary>
/// 有声听书详情标签页视图模型.
/// </summary>
internal sealed partial class AudiobookInfoSectionViewModel(AudiobookPageViewModel owner)
    : AudiobookSectionViewModelBase(AudiobookSectionType.Info, Resources.AudiobookTabInfo)
{
    public AudiobookPageViewModel Owner { get; } = owner;

    [ObservableProperty]
    public partial string BookTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Uri? CoverUri { get; set; }

    [ObservableProperty]
    public partial double Score { get; set; }

    [ObservableProperty]
    public partial long ActiveListenerCount { get; set; }

    [ObservableProperty]
    public partial long TotalListenCount { get; set; }

    [ObservableProperty]
    public partial long FavoriteCount { get; set; }

    [ObservableProperty]
    public partial long WordCount { get; set; }

    [ObservableProperty]
    public partial int DurationSeconds { get; set; }

    [ObservableProperty]
    public partial int ChapterCount { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ObservableCollection<string> Tags { get; set; } = [];

    [ObservableProperty]
    public partial bool IsFavorited { get; set; }

    [ObservableProperty]
    public partial bool IsFavoriteBusy { get; set; }

    [ObservableProperty]
    public partial bool IsLocalMode { get; set; }

    [ObservableProperty]
    public partial bool CanSwitchToOnlinePlayback { get; set; }

    [ObservableProperty]
    public partial bool IsCheckingOnlinePlayback { get; set; }

    [ObservableProperty]
    public partial bool CanReadAlong { get; set; }

    [ObservableProperty]
    public partial string AuthorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AuthorDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CopyrightOwner { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasCopyrightOwner { get; set; }

    [ObservableProperty]
    public partial long CreatedAtUnixSeconds { get; set; }

    [ObservableProperty]
    public partial long UpdatedAtUnixSeconds { get; set; }

    public bool HasAuthor => !string.IsNullOrWhiteSpace(AuthorName);

    [ObservableProperty]
    public partial string DownloadRangeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DownloadToneLabel { get; set; } = string.Empty;

    public void ApplyAudiobook(Audiobook ab, Uri? coverFallback, bool isLocalMode)
    {
        BookTitle = ab.Title;
        Description = ab.Description;
        CoverUri =
            !string.IsNullOrWhiteSpace(ab.CoverUrl)
            && Uri.TryCreate(ab.CoverUrl, UriKind.Absolute, out Uri? uri)
                ? uri
                : coverFallback;
        Score = ab.Score;
        ActiveListenerCount = ab.ActiveListenerCount;
        TotalListenCount = ab.TotalListenCount;
        FavoriteCount = ab.FavoriteCount;
        WordCount = ab.WordCount;
        DurationSeconds = (int)ab.Duration.TotalSeconds;
        ChapterCount = ab.ChapterCount;
        StatusText = ab.StatusText;
        IsLocalMode = isLocalMode;
        Tags =
        [
            with(
                ab.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal)
            ),
        ];
        AuthorName = ab.Author.Name;
        AuthorDescription = ab.Author.Description;
        CopyrightOwner = ab.CopyrightOwner?.Trim() ?? string.Empty;
        HasCopyrightOwner = !string.IsNullOrWhiteSpace(CopyrightOwner);
        CreatedAtUnixSeconds = ab.CreatedAtUnixSeconds;
        UpdatedAtUnixSeconds = ab.UpdatedAtUnixSeconds;
        OnPropertyChanged(nameof(HasAuthor));
    }

    [RelayCommand]
    private Task ToggleFavoriteAsync() => Owner.ToggleFavoriteAsync();

    [RelayCommand]
    private async Task SwitchToOnlinePlaybackAsync()
    {
        if (!IsLocalMode || IsCheckingOnlinePlayback)
        {
            return;
        }

        IsCheckingOnlinePlayback = true;
        try
        {
            await Owner.SwitchToOnlinePlaybackAsync();
        }
        finally
        {
            IsCheckingOnlinePlayback = false;
        }
    }

    [RelayCommand]
    private void OpenReadAlong() => Owner.OpenReadAlong();

    [RelayCommand]
    private void SearchByTag(string tag) => Owner.SearchByTag(tag);

    [RelayCommand]
    private Task DownloadCurrentChapterAsync() => Owner.DownloadCurrentChapterAsync();

    [RelayCommand]
    private Task DownloadAllChaptersAsync() => Owner.DownloadAllChaptersAsync();

    [RelayCommand]
    private Task DownloadSelectedRangeAsync(string? rangeText) =>
        Owner.DownloadSelectedRangeAsync(rangeText ?? DownloadRangeText);

    [RelayCommand]
    private Task DownloadCoverAsync() => Owner.DownloadCoverAsync();
}

/// <summary>
/// 有声听书音色切换标签页视图模型.
/// </summary>
internal sealed partial class AudiobookToneSectionViewModel(
    Action<AudiobookToneItemViewModel> onSelectTone
) : AudiobookSectionViewModelBase(AudiobookSectionType.Tone, Resources.AudiobookTabTone)
{
    private readonly Action<AudiobookToneItemViewModel> _onSelectTone = onSelectTone;

    [ObservableProperty]
    public partial ObservableCollection<AudiobookToneItemViewModel> HumanTones { get; set; } = [];

    [ObservableProperty]
    public partial ObservableCollection<AudiobookToneItemViewModel> AiTones { get; set; } = [];

    [ObservableProperty]
    public partial bool HasHumanTones { get; set; }

    [ObservableProperty]
    public partial bool HasAiTones { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    public void SetTones(IReadOnlyList<AudiobookToneOption> tones, int currentToneId)
    {
        List<AudiobookToneItemViewModel> human = [];
        List<AudiobookToneItemViewModel> ai = [];
        foreach (AudiobookToneOption option in tones)
        {
            AudiobookToneItemViewModel vm = new(option, _onSelectTone)
            {
                IsSelected = option.ToneId == currentToneId,
            };
            if (option.IsHuman)
            {
                human.Add(vm);
            }
            else
            {
                ai.Add(vm);
            }
        }

        HumanTones = [with(human)];
        AiTones = [with(ai)];
        HasHumanTones = human.Count > 0;
        HasAiTones = ai.Count > 0;
        IsEmpty = human.Count == 0 && ai.Count == 0;
    }

    public void UpdateSelectedTone(int currentToneId)
    {
        foreach (AudiobookToneItemViewModel item in HumanTones)
        {
            item.IsSelected = item.ToneId == currentToneId;
        }

        foreach (AudiobookToneItemViewModel item in AiTones)
        {
            item.IsSelected = item.ToneId == currentToneId;
        }
    }
}

/// <summary>
/// 主播其他 / 大家在听列表标签页视图模型.
/// </summary>
internal sealed partial class AudiobookListSectionViewModel(
    AudiobookSectionType sectionType,
    string title,
    string emptyText,
    Action<AudiobookRelatedCardItemViewModel> onOpenAudiobook
) : AudiobookSectionViewModelBase(sectionType, title)
{
    private readonly Action<AudiobookRelatedCardItemViewModel> _onOpenAudiobook = onOpenAudiobook;

    public string EmptyText { get; } = emptyText;

    [ObservableProperty]
    public partial ObservableCollection<AudiobookRelatedCardItemViewModel> Items { get; set; } = [];

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public void SetItems(IReadOnlyList<Audiobook> books)
    {
        Items =
        [
            with(books.Select(b => new AudiobookRelatedCardItemViewModel(b, _onOpenAudiobook))),
        ];
        IsEmpty = Items.Count == 0;
    }
}
