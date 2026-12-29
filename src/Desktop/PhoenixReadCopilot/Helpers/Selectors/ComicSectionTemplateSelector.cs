using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.View;

namespace PhoenixReadCopilot.Helpers.Selectors;

internal sealed partial class ComicSectionTemplateSelector : DataTemplateSelector
{
    public DataTemplate? CatalogTemplate { get; set; }
    public DataTemplate? InfoTemplate { get; set; }
    public DataTemplate? BookmarkTemplate { get; set; }
    public DataTemplate? ComicListTemplate { get; set; }
    public DataTemplate? NovelListTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
    {
        DataTemplate? template = item switch
        {
            ComicCatalogSectionViewModel => CatalogTemplate,
            ComicInfoSectionViewModel => InfoTemplate,
            ComicBookmarkSectionViewModel => BookmarkTemplate,
            ComicRecommendedSectionViewModel => ComicListTemplate,
            ComicRelatedNovelSectionViewModel => NovelListTemplate,
            _ => base.SelectTemplateCore(item, container),
        };

        return template ?? base.SelectTemplateCore(item, container);
    }
}
