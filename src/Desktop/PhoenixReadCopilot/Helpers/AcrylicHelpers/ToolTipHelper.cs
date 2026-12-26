using System.Runtime.CompilerServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="ToolTip"/> 启用亚克力背景并实时同步主题的附加属性辅助类.
/// </summary>
public static class ToolTipHelper
{
    private static readonly ConditionalWeakTable<
        ToolTip,
        CustomAcrylicBackdrop
    > AttachedBackdrops = [];

    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(ToolTipHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(ToolTip toolTip) =>
        (bool)toolTip.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(ToolTip toolTip, bool value) =>
        toolTip.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not ToolTip toolTip)
        {
            return;
        }

        if (AttachedBackdrops.TryGetValue(toolTip, out _))
        {
            return;
        }

        CustomAcrylicBackdrop backdrop = new();
        AttachedBackdrops.Add(toolTip, backdrop);

        toolTip.Loading += OnToolTipLoading;
        toolTip.Opened += OnToolTipOpened;
        toolTip.ActualThemeChanged += OnToolTipActualThemeChanged;
    }

    private static void OnToolTipLoading(FrameworkElement sender, object args)
    {
        if (
            sender is not ToolTip toolTip
            || !AttachedBackdrops.TryGetValue(toolTip, out CustomAcrylicBackdrop? backdrop)
        )
        {
            return;
        }

        ApplyBackdropAndTheme(toolTip, backdrop);
    }

    private static void OnToolTipOpened(object sender, RoutedEventArgs e)
    {
        if (
            sender is not ToolTip toolTip
            || !AttachedBackdrops.TryGetValue(toolTip, out CustomAcrylicBackdrop? backdrop)
        )
        {
            return;
        }

        ApplyBackdropAndTheme(toolTip, backdrop);
    }

    private static void OnToolTipActualThemeChanged(FrameworkElement sender, object args)
    {
        if (
            sender is not ToolTip toolTip
            || !AttachedBackdrops.TryGetValue(toolTip, out CustomAcrylicBackdrop? backdrop)
        )
        {
            return;
        }

        backdrop.RequestedTheme = toolTip.ActualTheme;
    }

    private static void ApplyBackdropAndTheme(ToolTip toolTip, CustomAcrylicBackdrop backdrop)
    {
        backdrop.RequestedTheme = toolTip.ActualTheme;

        if (toolTip.Parent is not Popup popup)
        {
            return;
        }

        if (popup.SystemBackdrop is null)
        {
            // Popup 打开时设置 SystemBackdrop 会立即连接控制器，必须先同步 RequestedTheme.
            popup.SystemBackdrop = backdrop;
            toolTip.Background = new SolidColorBrush(Colors.Transparent);
        }
        else if (popup.SystemBackdrop is CustomAcrylicBackdrop existingBackdrop)
        {
            existingBackdrop.RequestedTheme = toolTip.ActualTheme;
        }
    }
}
