namespace PhoenixReadCopilot.Core.Models.Appearance;

/// <summary>
/// 富文本（支持表情与图片）.
/// </summary>
public sealed class EmoteText(
    string text,
    Dictionary<string, Uri>? emotes,
    IList<Uri>? pictures = null
)
{
    /// <summary>
    /// 完整文本.
    /// </summary>
    public string Text { get; } = text ?? string.Empty;

    /// <summary>
    /// 表情索引.
    /// </summary>
    public Dictionary<string, Uri>? Emotes { get; } = emotes;

    /// <summary>
    /// 评论图片.
    /// </summary>
    public IList<Uri>? Pictures { get; } = pictures;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmoteText"/> class with pictures.
    /// </summary>
    public EmoteText(string text, IList<Uri>? pictures = null)
        : this(text, null, pictures) { }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        if (obj is EmoteText emoteText)
        {
            return Text == emoteText.Text;
        }

        return false;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Text);
    }
}
