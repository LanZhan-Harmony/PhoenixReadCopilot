using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Controls.Comic;

/// <summary>
/// 漫画页右栏内容容器.
/// </summary>
internal sealed partial class ComicSideBody : UserControl
{
    public ComicPageViewModel? ViewModel
    {
        get => (ComicPageViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(ComicPageViewModel),
        typeof(ComicSideBody),
        new PropertyMetadata(null)
    );

    public ComicSideBody()
    {
        InitializeComponent();
    }
}
