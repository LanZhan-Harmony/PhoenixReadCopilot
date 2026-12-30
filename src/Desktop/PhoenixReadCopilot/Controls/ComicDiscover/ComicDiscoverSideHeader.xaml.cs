using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.ComicDiscover;

/// <summary>
/// 漫画发现页侧边栏标题.
/// </summary>
internal sealed partial class ComicDiscoverSideHeader : UserControl
{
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
        typeof(ComicDiscoverSideHeader),
        new PropertyMetadata(null)
    );

    public ComicDiscoverSideHeader()
    {
        InitializeComponent();
    }
}
