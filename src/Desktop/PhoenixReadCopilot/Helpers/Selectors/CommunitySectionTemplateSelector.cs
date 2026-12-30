using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Helpers.Selectors;

/// <summary>
/// 社区发现页分区内容数据模板选择器.
/// </summary>
internal sealed partial class CommunitySectionTemplateSelector : DataTemplateSelector
{
    /// <summary>
    /// 图文帖子列表模板.
    /// </summary>
    public DataTemplate? PostTemplate { get; set; }

    /// <summary>
    /// 独立短视频列表模板.
    /// </summary>
    public DataTemplate? ShortVideoTemplate { get; set; }

    /// <inheritdoc/>
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);

    /// <inheritdoc/>
    protected override DataTemplate? SelectTemplateCore(object item)
    {
        if (item is CommunitySectionItemViewModel section)
        {
            return section.SectionType == CommunitySectionType.ShortVideo
                ? ShortVideoTemplate
                : PostTemplate;
        }

        return PostTemplate;
    }
}
