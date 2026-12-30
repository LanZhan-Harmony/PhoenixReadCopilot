using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.NovelDiscover;

/// <summary>
/// 小说发现页侧边栏标题.
/// </summary>
internal sealed partial class NovelDiscoverSideHeader : UserControl
{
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
        typeof(NovelDiscoverSideHeader),
        new PropertyMetadata(null)
    );

    public NovelDiscoverSideHeader()
    {
        InitializeComponent();
    }
}
