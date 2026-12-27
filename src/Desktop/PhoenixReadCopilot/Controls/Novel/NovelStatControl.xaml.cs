using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说统计信息控件（仿 VideoStatControl）.
/// </summary>
internal sealed partial class NovelStatControl : UserControl
{
    public NovelInfoSectionViewModel? ViewModel
    {
        get => (NovelInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelInfoSectionViewModel),
        typeof(NovelStatControl),
        new PropertyMetadata(null)
    );

    public NovelStatControl()
    {
        InitializeComponent();
    }
}
