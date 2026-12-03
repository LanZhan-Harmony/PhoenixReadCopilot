using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.ViewModels;
using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Helpers.Selectors;

internal sealed partial class SearchSectionTemplateSelector : DataTemplateSelector
{
    public DataTemplate? DramaTemplate { get; set; }
    public DataTemplate? VideoTemplate { get; set; }
    public DataTemplate? DiscussionTemplate { get; set; }
    public DataTemplate? UserTemplate { get; set; }
    public DataTemplate? BookTemplate { get; set; }
    public DataTemplate? AudiobookTemplate { get; set; }

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container)
    {
        if (item is ISearchSectionDetailViewModel vm)
        {
            DataTemplate? template = vm.SectionType switch
            {
                SearchSectionType.Drama => DramaTemplate,
                SearchSectionType.Video => VideoTemplate,
                SearchSectionType.Discussion => DiscussionTemplate,
                SearchSectionType.User => UserTemplate,
                SearchSectionType.Book => BookTemplate,
                SearchSectionType.Audiobook => AudiobookTemplate,
                _ => throw new ArgumentOutOfRangeException(
                    nameof(vm.SectionType),
                    vm.SectionType,
                    null
                ),
            };
            if (template is not null)
            {
                return template;
            }
        }

        return base.SelectTemplateCore(item, container);
    }
}
