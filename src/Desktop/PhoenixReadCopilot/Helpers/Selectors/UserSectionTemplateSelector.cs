using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadApi;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.ViewModels.Items;

namespace PhoenixReadCopilot.Helpers.Selectors;

/// <summary>
/// 用户空间主体内容数据模板选择器（基于选中的 Section 或 SubTab 自动选择对应专用视图模板）.
/// </summary>
internal sealed partial class UserSectionTemplateSelector : DataTemplateSelector
{
    public DataTemplate? DramaTemplate { get; set; }
    public DataTemplate? VideoAlbumTemplate { get; set; }
    public DataTemplate? ShortVideoTemplate { get; set; }
    public DataTemplate? PostTemplate { get; set; }
    public DataTemplate? BookTemplate { get; set; }
    public DataTemplate? AudiobookTemplate { get; set; }
    public DataTemplate? ReviewTemplate { get; set; }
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
                "Circle" => PostTemplate ?? DramaTemplate,
                "Follows" or "Fans" => RelationTemplate,
                "Reservation" => ReservationTemplate ?? DramaTemplate,
                _ => DramaTemplate,
            };
        }

        if (item is UserSpaceSubTabItemViewModel subTab)
        {
            if (subTab.Value is PhoenixContentType contentType)
            {
                return contentType switch
                {
                    PhoenixContentType.VideoAlbum => VideoAlbumTemplate ?? DramaTemplate,
                    PhoenixContentType.ShortVideo => ShortVideoTemplate ?? DramaTemplate,
                    PhoenixContentType.Post => PostTemplate ?? DramaTemplate,
                    PhoenixContentType.Book => BookTemplate ?? DramaTemplate,
                    PhoenixContentType.Audiobook => AudiobookTemplate ?? DramaTemplate,
                    _ => DramaTemplate,
                };
            }

            if (subTab.Value is ViewLaterType vlType)
            {
                return vlType switch
                {
                    ViewLaterType.VideoAlbum => VideoAlbumTemplate ?? DramaTemplate,
                    ViewLaterType.ShortVideo => ShortVideoTemplate ?? DramaTemplate,
                    ViewLaterType.Post => PostTemplate ?? DramaTemplate,
                    ViewLaterType.Book => BookTemplate ?? DramaTemplate,
                    ViewLaterType.Audiobook => AudiobookTemplate ?? DramaTemplate,
                    _ => DramaTemplate,
                };
            }

            if (subTab.Value is DownloadContentType dlType)
            {
                return dlType switch
                {
                    DownloadContentType.VideoAlbum => VideoAlbumTemplate ?? DramaTemplate,
                    DownloadContentType.ShortVideo => ShortVideoTemplate ?? DramaTemplate,
                    DownloadContentType.Post => PostTemplate ?? DramaTemplate,
                    DownloadContentType.Novel or DownloadContentType.Comic => BookTemplate
                        ?? DramaTemplate,
                    DownloadContentType.Audiobook => AudiobookTemplate ?? DramaTemplate,
                    _ => DramaTemplate,
                };
            }

            if (subTab.Value is LikeType likeType)
            {
                return likeType switch
                {
                    LikeType.VideoAlbum => VideoAlbumTemplate ?? DramaTemplate,
                    LikeType.ShortVideo => ShortVideoTemplate ?? DramaTemplate,
                    LikeType.Post => PostTemplate ?? DramaTemplate,
                    _ => DramaTemplate,
                };
            }

            if (subTab.Value is UserWorkSubTab workTab)
            {
                return workTab switch
                {
                    UserWorkSubTab.Review => ReviewTemplate,
                    UserWorkSubTab.Reservation => ReservationTemplate ?? DramaTemplate,
                    UserWorkSubTab.VideoAlbum => VideoAlbumTemplate ?? DramaTemplate,
                    _ => DramaTemplate,
                };
            }

            if (
                subTab.Value is string circleTag
                && circleTag.StartsWith("Circle", StringComparison.Ordinal)
            )
            {
                return string.Equals(circleTag, "CircleVideo", StringComparison.Ordinal)
                    ? ShortVideoTemplate ?? DramaTemplate
                    : PostTemplate ?? DramaTemplate;
            }

            if (subTab.Value is bool)
            {
                return ReservationTemplate ?? DramaTemplate;
            }
        }

        return DramaTemplate;
    }
}
