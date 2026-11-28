using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Extensions;

/// <summary>
/// 用户空间主体内容数据模板选择器（基于选中的 Section 或 SubTab 自动选择对应视图模板）.
/// </summary>
internal sealed partial class UserSectionTemplateSelector : DataTemplateSelector
{
    public DataTemplate? DramaTemplate { get; set; }
    public DataTemplate? ContentCardTemplate { get; set; }
    public DataTemplate? ReviewTemplate { get; set; }
    public DataTemplate? CircleTemplate { get; set; }
    public DataTemplate? RelationTemplate { get; set; }
    public DataTemplate? ReservationTemplate { get; set; }

    /// <inheritdoc/>
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) =>
        SelectTemplateCore(item);

    /// <inheritdoc/>
    protected override DataTemplate? SelectTemplateCore(object item)
    {
        if (item is UserSpaceSectionItemViewModel section)
        {
            return section.Id switch
            {
                "Reviews" => ReviewTemplate,
                "Circle" => CircleTemplate,
                "Follows" or "Fans" => RelationTemplate,
                "Reservation" => ReservationTemplate ?? DramaTemplate,
                _ => DramaTemplate,
            };
        }

        if (item is UserSpaceSubTabItemViewModel subTab)
        {
            if (subTab.Value is HistoryContentType contentType)
            {
                return contentType == HistoryContentType.Drama
                    ? DramaTemplate
                    : ContentCardTemplate ?? DramaTemplate;
            }

            if (subTab.Value is UserWorkSubTab workTab)
            {
                return workTab switch
                {
                    UserWorkSubTab.Review => ReviewTemplate,
                    UserWorkSubTab.Reservation => ReservationTemplate ?? DramaTemplate,
                    UserWorkSubTab.Collection => ContentCardTemplate ?? DramaTemplate,
                    _ => DramaTemplate,
                };
            }

            if (subTab.Value is string circleTag && circleTag.StartsWith("Circle", StringComparison.Ordinal))
            {
                return CircleTemplate;
            }

            if (subTab.Value is bool)
            {
                return ReservationTemplate ?? DramaTemplate;
            }

            return DramaTemplate;
        }

        return DramaTemplate;
    }
}
