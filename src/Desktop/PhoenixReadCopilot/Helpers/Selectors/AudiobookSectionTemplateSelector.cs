using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Helpers.Selectors;

/// <summary>
/// 有声听书右侧栏标签内容模板选择器.
/// </summary>
internal sealed partial class AudiobookSectionTemplateSelector : DataTemplateSelector
{
    public DataTemplate? CatalogTemplate { get; set; }
    public DataTemplate? InfoTemplate { get; set; }
    public DataTemplate? ToneTemplate { get; set; }
    public DataTemplate? AudiobookListTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
    {
        DataTemplate? template = item switch
        {
            AudiobookCatalogSectionViewModel => CatalogTemplate,
            AudiobookInfoSectionViewModel => InfoTemplate,
            AudiobookToneSectionViewModel => ToneTemplate,
            AudiobookListSectionViewModel => AudiobookListTemplate,
            _ => base.SelectTemplateCore(item, container),
        };

        return template ?? base.SelectTemplateCore(item, container);
    }
}
