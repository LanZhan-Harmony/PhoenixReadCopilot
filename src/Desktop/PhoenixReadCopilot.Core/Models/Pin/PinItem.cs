using PhoenixReadCopilot.Core.Enums;

namespace PhoenixReadCopilot.Core.Models.Pin;

/// <summary>
/// 固定项.
/// </summary>
public sealed class PinItem(string id, string title, string coverUrl, PinType type)
{
    /// <summary>
    /// 封面.
    /// </summary>
    public string CoverUrl { get; set; } = coverUrl;

    /// <summary>
    /// 标题.
    /// </summary>
    public string Title { get; set; } = title;

    /// <summary>
    /// 标识符.
    /// </summary>
    public string Id { get; set; } = id;

    /// <summary>
    /// 类型.
    /// </summary>
    public PinType Type { get; set; } = type;

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is PinItem item && Id == item.Id;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Id);
    }
}
