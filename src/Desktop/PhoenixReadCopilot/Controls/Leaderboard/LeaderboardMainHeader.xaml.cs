using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Leaderboard;

/// <summary>
/// 榜单页面主标题.
/// </summary>
internal sealed partial class LeaderboardMainHeader : UserControl
{
    private bool _isUpdatingBoardItems;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public LeaderboardPageViewModel? ViewModel
    {
        get => (LeaderboardPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(LeaderboardPageViewModel),
        typeof(LeaderboardMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((LeaderboardMainHeader)d).OnViewModelChanged(
                e.OldValue as LeaderboardPageViewModel,
                e.NewValue as LeaderboardPageViewModel
            )
        )
    );

    public LeaderboardMainHeader()
    {
        InitializeComponent();
    }

    private void OnViewModelChanged(
        LeaderboardPageViewModel? oldValue,
        LeaderboardPageViewModel? newValue
    )
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;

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
        else if (e.PropertyName == nameof(ViewModel.CurrentBoard))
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
            string? currentBoardId = ViewModel.CurrentBoard?.Id;

            foreach (ShortDramaLeaderboardBoard board in category.Boards)
            {
                SelectorBarItem item = new() { Text = board.Name, Tag = board.Id };
                BoardSelector.Items.Add(item);

                if (
                    currentBoardId is not null
                    && string.Equals(board.Id, currentBoardId, StringComparison.Ordinal)
                )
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
        if (_isUpdatingBoardItems || ViewModel?.CurrentBoard is not { } currentBoard)
        {
            return;
        }

        SelectorBarItem? match = BoardSelector.Items.FirstOrDefault(item =>
            string.Equals(item.Tag as string, currentBoard.Id, StringComparison.Ordinal)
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

        if (sender.SelectedItem?.Tag is string boardId)
        {
            _ = ViewModel?.ChangeBoardAsync(boardId);
        }
    }

    private void OnHistoryOptionClick(object sender, RoutedEventArgs e)
    {
        if (
            sender is FrameworkElement { DataContext: LeaderboardFilterItemViewModel option }
            && ViewModel is not null
        )
        {
            HistoryFlyout.Hide();
            _ = ViewModel.SelectHistoryOptionAsync(option);
        }
    }

    private void OnResetHistoryClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            HistoryFlyout.Hide();
            _ = ViewModel.SelectHistoryOptionAsync(null);
        }
    }

    private void OnFilterOptionClick(object sender, RoutedEventArgs e)
    {
        if (
            sender is FrameworkElement { DataContext: LeaderboardFilterItemViewModel option }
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
