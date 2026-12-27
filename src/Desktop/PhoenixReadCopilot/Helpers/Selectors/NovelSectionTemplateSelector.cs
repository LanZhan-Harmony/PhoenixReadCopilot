using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Helpers.Selectors;

internal sealed partial class NovelSectionTemplateSelector : DataTemplateSelector
{
    public DataTemplate? CatalogTemplate { get; set; }
    public DataTemplate? InfoTemplate { get; set; }
    public DataTemplate? BookmarkTemplate { get; set; }
    public DataTemplate? NovelListTemplate { get; set; }
    public DataTemplate? AdaptationTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
    {
        DataTemplate? template = item switch
        {
            NovelCatalogSectionViewModel => CatalogTemplate,
            NovelInfoSectionViewModel => InfoTemplate,
            NovelBookmarkSectionViewModel => BookmarkTemplate,
            NovelListSectionViewModel => NovelListTemplate,
            NovelAdaptationSectionViewModel => AdaptationTemplate,
            _ => base.SelectTemplateCore(item, container),
        };

        return template ?? base.SelectTemplateCore(item, container);
    }
}
