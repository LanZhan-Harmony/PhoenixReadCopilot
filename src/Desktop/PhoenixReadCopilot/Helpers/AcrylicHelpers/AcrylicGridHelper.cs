using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 亚克力辅助类专用的网格跨行跨列工具.
/// </summary>
internal static class AcrylicGridHelper
{
    /// <summary>
    /// 让元素跨满目标 <see cref="Grid"/> 的所有行与列.
    /// </summary>
    public static void SpanGrid(
        FrameworkElement element,
        Grid grid,
        bool spanRows = true,
        bool spanColumns = true
    )
    {
        if (spanRows && grid.RowDefinitions.Count > 0)
        {
            Grid.SetRowSpan(element, grid.RowDefinitions.Count);
        }

        if (spanColumns && grid.ColumnDefinitions.Count > 0)
        {
            Grid.SetColumnSpan(element, grid.ColumnDefinitions.Count);
        }
    }
}
