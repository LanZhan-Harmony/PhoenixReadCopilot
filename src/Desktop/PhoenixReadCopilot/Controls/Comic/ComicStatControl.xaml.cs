using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画详情统计信息控件.
/// </summary>
internal sealed partial class ComicStatControl : UserControl
{
    public ComicInfoSectionViewModel? ViewModel
    {
        get => (ComicInfoSectionViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicInfoSectionViewModel),
        typeof(ComicStatControl),
        new PropertyMetadata(null)
    );

    public ComicStatControl()
    {
        InitializeComponent();
    }
}
