using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Helpers.Selectors;

/// <summary>
/// 小说改编作品条目模板选择器（支持短剧与有声听书混排）.
/// </summary>
internal sealed partial class NovelAdaptationItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? DramaTemplate { get; set; }

    public DataTemplate? AudiobookTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item)
    {
        DataTemplate? template = item switch
        {
            NovelAdaptationDramaItemViewModel => DramaTemplate,
            NovelAdaptationAudiobookItemViewModel => AudiobookTemplate,
            _ => null,
        };

        return template ?? base.SelectTemplateCore(item);
    }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);
}
