using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Models.Filter;
using PhoenixReadCopilot.ViewModels.Items;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Filter;

/// <summary>
/// 筛选索引侧边栏控件.
/// </summary>
internal sealed partial class FilterIndexSideControl : UserControl
{
    public FilterPageViewModel? ViewModel
    {
        get => (FilterPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(FilterPageViewModel),
        typeof(FilterIndexSideControl),
        new PropertyMetadata(null)
    );

    public FilterIndexSideControl()
    {
        InitializeComponent();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (
            sender is ComboBox
            {
                SelectedItem: Condition condition,
                Tag: IndexFilterViewModel viewModel
            }
        )
        {
            viewModel.ChangeCondition(condition);
        }
    }
}
