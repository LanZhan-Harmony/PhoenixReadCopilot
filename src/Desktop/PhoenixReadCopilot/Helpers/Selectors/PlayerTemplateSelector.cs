using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Helpers.Selectors;

internal sealed partial class PlayerTemplateSelector : DataTemplateSelector
{
    public DataTemplate? FFmpegTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
    {
        if (item is FFmpegPlayerViewModel && FFmpegTemplate is not null)
        {
            return FFmpegTemplate;
        }

        return base.SelectTemplateCore(item, container);
    }
}
