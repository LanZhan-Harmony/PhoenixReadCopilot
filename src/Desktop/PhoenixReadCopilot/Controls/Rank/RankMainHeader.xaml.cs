using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Rank;

/// <summary>
/// 榜单页面主标题.
/// </summary>
internal sealed partial class RankMainHeader : UserControl
{
    private bool _isUpdatingBoardItems;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public RankPageViewModel? ViewModel
    {
        get => (RankPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(RankPageViewModel),
        typeof(RankMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((RankMainHeader)d).OnViewModelChanged(
                e.OldValue as RankPageViewModel,
                e.NewValue as RankPageViewModel
            )
        )
    );

    public RankMainHeader()
    {
        InitializeComponent();
    }

    private void OnViewModelChanged(RankPageViewModel? oldValue, RankPageViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (newValue is not null && IsLoaded)
        {
            newValue.PropertyChanged += OnViewModelPropertyChanged;
            UpdateBoardItems();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        UpdateBoardItems();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewModel.SelectedSection))
        {
            UpdateBoardItems();
        }
        else if (e.PropertyName == nameof(ViewModel.CurrentLeaderboardType))
        {
            SyncSelectedBoard();
        }
    }

    private void UpdateBoardItems()
    {
        if (ViewModel?.SelectedSection?.Category is not { } category)
        {
            return;
        }

        try
        {
            _isUpdatingBoardItems = true;
            BoardSelector.SelectionChanged -= OnBoardSelectionChanged;
            BoardSelector.Items.Clear();
            SelectorBarItem? targetItem = null;

            foreach (
                (
                    string title,
                    ShortDramaLeaderboardType boardType
                ) in RankPageViewModel.GetBoardsForCategory(category)
            )
            {
                SelectorBarItem item = new() { Text = title, Tag = boardType.ToString() };
                BoardSelector.Items.Add(item);

                if (boardType == ViewModel.CurrentLeaderboardType)
                {
                    targetItem = item;
                }
            }

            BoardSelector.SelectedItem = targetItem ?? BoardSelector.Items.FirstOrDefault();
        }
        finally
        {
            BoardSelector.SelectionChanged += OnBoardSelectionChanged;
            _isUpdatingBoardItems = false;
        }
    }

    private void SyncSelectedBoard()
    {
        if (_isUpdatingBoardItems || ViewModel is null)
        {
            return;
        }

        string currentTag = ViewModel.CurrentLeaderboardType.ToString();
        SelectorBarItem? match = BoardSelector.Items.FirstOrDefault(item =>
            item.Tag as string == currentTag
        );
        if (match is not null && BoardSelector.SelectedItem != match)
        {
            try
            {
                _isUpdatingBoardItems = true;
                BoardSelector.SelectionChanged -= OnBoardSelectionChanged;
                BoardSelector.SelectedItem = match;
            }
            finally
            {
                BoardSelector.SelectionChanged += OnBoardSelectionChanged;
                _isUpdatingBoardItems = false;
            }
        }
    }

    private void OnBoardSelectionChanged(
        SelectorBar sender,
        SelectorBarSelectionChangedEventArgs args
    )
    {
        if (_isUpdatingBoardItems)
        {
            return;
        }

        if (sender.SelectedItem?.Tag is string boardTypeName)
        {
            _ = ViewModel?.ChangeLeaderboardTypeAsync(boardTypeName);
        }
    }

    private void OnFilterOptionClick(object sender, RoutedEventArgs e)
    {
        if (
            sender is FrameworkElement { DataContext: RankFilterOptionViewModel option }
            && ViewModel is not null
        )
        {
            FilterFlyout.Hide();
            _ = ViewModel.SelectFilterOptionAsync(option);
        }
    }

    private void OnResetFilterClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            FilterFlyout.Hide();
            _ = ViewModel.SelectFilterOptionAsync(null);
        }
    }
}
