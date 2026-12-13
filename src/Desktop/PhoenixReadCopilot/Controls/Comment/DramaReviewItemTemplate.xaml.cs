using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.ViewModels.Components;

namespace PhoenixReadCopilot.Controls.Comment;

/// <summary>
/// 剧评列表项数据模板字典.
/// </summary>
internal sealed partial class DramaReviewItemTemplate : ResourceDictionary
{
    public DramaReviewItemTemplate()
    {
        InitializeComponent();
    }

    private void OnReviewItemContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (
            sender
            is not FrameworkElement { DataContext: DramaReviewItemViewModel { CanDelete: true } }
        )
        {
            args.Handled = true;
        }
    }
}
