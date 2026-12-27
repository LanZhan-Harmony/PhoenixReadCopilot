using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Novel;

/// <summary>
/// 小说页右栏主体内容容器.
/// </summary>
internal sealed partial class NovelSideBody : UserControl
{
    public NovelPageViewModel? ViewModel
    {
        get => (NovelPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(NovelPageViewModel),
        typeof(NovelSideBody),
        new PropertyMetadata(null)
    );

    public NovelSideBody()
    {
        InitializeComponent();
    }
}
