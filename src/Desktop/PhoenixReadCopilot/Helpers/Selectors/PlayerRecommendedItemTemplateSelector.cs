using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Helpers.Selectors;

/// <summary>
/// 播放器侧栏推荐条目模板选择器（支持短剧、小说、图文混排）.
/// </summary>
internal sealed partial class PlayerRecommendedItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? DramaTemplate { get; set; }

    public DataTemplate? NovelTemplate { get; set; }

    public DataTemplate? PostTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item)
    {
        DataTemplate? template = item switch
        {
            DramaItemViewModel => DramaTemplate,
            PlayerRecommendedNovelItemViewModel => NovelTemplate,
            PlayerRecommendedPostItemViewModel => PostTemplate,
            _ => null,
        };

        return template ?? base.SelectTemplateCore(item);
    }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);
}
