using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.ComicDiscover;

/// <summary>
/// 漫画发现页主体顶栏（纯文字标题、推荐榜/男生榜/女生榜 SelectorBar、刷新按钮）.
/// </summary>
internal sealed partial class ComicDiscoverMainHeader : UserControl
{
    private bool _isUpdatingBoard;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public ComicDiscoverPageViewModel? ViewModel
    {
        get => (ComicDiscoverPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicDiscoverPageViewModel),
        typeof(ComicDiscoverMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((ComicDiscoverMainHeader)d).OnViewModelChanged(
                e.OldValue as ComicDiscoverPageViewModel,
                e.NewValue as ComicDiscoverPageViewModel
            )
        )
    );

    public ComicDiscoverMainHeader()
    {
        InitializeComponent();
    }

    private void OnViewModelChanged(
        ComicDiscoverPageViewModel? oldValue,
        ComicDiscoverPageViewModel? newValue
    )
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;

        if (newValue is not null && IsLoaded)
        {
            newValue.PropertyChanged += OnViewModelPropertyChanged;
            SyncSelectedBoard();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        SyncSelectedBoard();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName
            is nameof(ComicDiscoverPageViewModel.CurrentLeaderboardType)
                or nameof(ComicDiscoverPageViewModel.SelectedSection)
        )
        {
            SyncSelectedBoard();
        }
    }

    private void SyncSelectedBoard()
    {
        if (_isUpdatingBoard || ViewModel is null)
        {
            return;
        }

        SelectorBarItem target = ViewModel.CurrentLeaderboardType switch
        {
            ComicLeaderboardType.Male => MaleBoardItem,
            ComicLeaderboardType.Female => FemaleBoardItem,
            _ => RecommendBoardItem,
        };

        if (ReferenceEquals(BoardSelector.SelectedItem, target))
        {
            return;
        }

        try
        {
            _isUpdatingBoard = true;
            BoardSelector.SelectionChanged -= OnBoardSelectionChanged;
            BoardSelector.SelectedItem = target;
        }
        finally
        {
            BoardSelector.SelectionChanged += OnBoardSelectionChanged;
            _isUpdatingBoard = false;
        }
    }

    private void OnBoardSelectionChanged(
        SelectorBar sender,
        SelectorBarSelectionChangedEventArgs args
    )
    {
        if (_isUpdatingBoard)
        {
            return;
        }

        if (
            sender.SelectedItem?.Tag is string tag
            && Enum.TryParse(tag, out ComicLeaderboardType type)
        )
        {
            _ = ViewModel?.ChangeLeaderboardTypeAsync(type);
        }
    }
}
