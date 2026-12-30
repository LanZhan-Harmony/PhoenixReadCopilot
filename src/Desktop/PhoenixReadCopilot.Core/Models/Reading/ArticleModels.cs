using PhoenixReadApi;
using PhoenixReadCopilot.Core.Models.Download;

namespace PhoenixReadCopilot.Core.Models.Reading;

/// <summary>
/// 导航至 ArticlePage 的参数.
/// </summary>
public sealed record ArticleNavigationArgs(
    string PostId,
    string Title = "",
    Post? Post = null,
    int InitialImageIndex = 0,
    LocalLibraryEntry? LocalEntry = null,
    bool IsIncognito = false
)
{
    /// <summary>
    /// 从帖子对象构造导航参数.
    /// </summary>
    public static ArticleNavigationArgs FromPost(
        Post post,
        int initialImageIndex = 0,
        LocalLibraryEntry? localEntry = null,
        bool isIncognito = false
    ) =>
        new(
            post.Id,
            !string.IsNullOrWhiteSpace(post.Title) ? post.Title : post.Author.Name,
            post,
            initialImageIndex,
            localEntry,
            isIncognito
        );
}
