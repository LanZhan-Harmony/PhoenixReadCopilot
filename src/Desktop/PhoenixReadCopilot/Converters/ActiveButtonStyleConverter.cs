using Microsoft.UI.Xaml;

namespace PhoenixReadCopilot.Converters;

internal static partial class Converter
{
    /// <summary>
    /// 激活态操作按钮样式（点赞 / 收藏 / 关注共用）.
    /// </summary>
    public static Style? ActiveButtonStyle(bool isActive) =>
        Application.Current.Resources[isActive ? "AccentButtonStyle" : "DefaultButtonStyle"]
        as Style;
}
