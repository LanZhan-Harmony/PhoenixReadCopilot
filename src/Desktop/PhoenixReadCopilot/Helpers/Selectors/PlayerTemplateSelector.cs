using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Helpers.Selectors;

internal sealed partial class PlayerTemplateSelector : DataTemplateSelector
{
    public DataTemplate? FFmpegTemplate { get; set; }

    public DataTemplate? MpvTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
    {
        /*if (item is FFmpegPlayerViewModel && FFmpegTemplate is not null)
        {
            return FFmpegTemplate;
        }*/

        if (item is MpvPlayerViewModel && MpvTemplate is not null)
        {
            return MpvTemplate;
        }

        return base.SelectTemplateCore(item, container);
    }
}
