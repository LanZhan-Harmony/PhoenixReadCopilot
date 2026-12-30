using System.ComponentModel;
using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.NovelDiscover;

/// <summary>
/// 小说发现页主体顶栏（纯文字标题、动态二级榜单 SelectorBar、男女频 Segmented、换一换/刷新按钮）.
/// </summary>
internal sealed partial class NovelDiscoverMainHeader : UserControl
{
    private bool _isUpdatingBoardItems;
    private bool _isUpdatingAudience;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public NovelDiscoverPageViewModel? ViewModel
    {
        get => (NovelDiscoverPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelDiscoverPageViewModel),
        typeof(NovelDiscoverMainHeader),
        new PropertyMetadata(null, (d, e) =>
            ((NovelDiscoverMainHeader)d).OnViewModelChanged(
                e.OldValue as NovelDiscoverPageViewModel,
                e.NewValue as NovelDiscoverPageViewModel
            )
        )
    );

    public NovelDiscoverMainHeader()
    {
        InitializeComponent();
    }

    private void OnViewModelChanged(
        NovelDiscoverPageViewModel? oldValue,
        NovelDiscoverPageViewModel? newValue
    )
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;

        if (newValue is not null && IsLoaded)
        {
            newValue.PropertyChanged += OnViewModelPropertyChanged;
            UpdateBoardItems();
            SyncSelectedAudience();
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
        SyncSelectedAudience();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel?.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NovelDiscoverPageViewModel.SelectedSection))
        {
            UpdateBoardItems();
        }
        else if (e.PropertyName == nameof(NovelDiscoverPageViewModel.CurrentBoard))
        {
            SyncSelectedBoard();
        }
        else if (
            e.PropertyName
            is nameof(NovelDiscoverPageViewModel.CurrentAudience)
                or nameof(NovelDiscoverPageViewModel.SupportsAudienceFilter)
        )
        {
            SyncSelectedAudience();
        }
    }

    private void UpdateBoardItems()
    {
        try
        {
            _isUpdatingBoardItems = true;
            BoardSelector.SelectionChanged -= OnBoardSelectionChanged;
            BoardSelector.Items.Clear();

            if (ViewModel?.SelectedSection?.Category is not { } category)
            {
                return;
            }

            SelectorBarItem? targetItem = null;
            string? currentBoardId = ViewModel.CurrentBoard?.Id;

            foreach (NovelLeaderboardBoard board in category.Boards)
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

    private void SyncSelectedAudience()
    {
        if (_isUpdatingAudience)
        {
            return;
        }

        SegmentedItem? target = ViewModel?.CurrentAudience switch
        {
            AudienceChannel.Female => FemaleAudienceItem,
            AudienceChannel.Male => MaleAudienceItem,
            _ => null,
        };

        if (ReferenceEquals(AudienceSegmented.SelectedItem, target))
        {
            return;
        }

        try
        {
            _isUpdatingAudience = true;
            AudienceSegmented.SelectionChanged -= OnAudienceSelectionChanged;
            AudienceSegmented.SelectedItem = target;
        }
        finally
        {
            AudienceSegmented.SelectionChanged += OnAudienceSelectionChanged;
            _isUpdatingAudience = false;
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

    private void OnAudienceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingAudience)
        {
            return;
        }

        if (
            AudienceSegmented.SelectedItem is SegmentedItem { Tag: string tag }
            && Enum.TryParse(tag, out AudienceChannel audience)
            && audience is AudienceChannel.Male or AudienceChannel.Female
        )
        {
            _ = ViewModel?.ChangeAudienceAsync(audience);
        }
    }
}
