using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

/// <summary>
/// 为 <see cref="TeachingTip"/> 启用亚克力背景的附加属性辅助类.
/// </summary>
public static class TeachingTipHelper
{
    public static readonly DependencyProperty AcrylicWorkaroundProperty =
        DependencyProperty.RegisterAttached(
            "AcrylicWorkaround",
            typeof(bool),
            typeof(TeachingTipHelper),
            new PropertyMetadata(false, OnAcrylicWorkaroundChanged)
        );

    public static bool GetAcrylicWorkaround(TeachingTip teachingTip) =>
        (bool)teachingTip.GetValue(AcrylicWorkaroundProperty);

    public static void SetAcrylicWorkaround(TeachingTip teachingTip, bool value) =>
        teachingTip.SetValue(AcrylicWorkaroundProperty, value);

    private static void OnAcrylicWorkaroundChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (e.NewValue is not true || d is not TeachingTip teachingTip)
        {
            return;
        }

        // 关闭 RootBounds 限制才能模糊窗口背后的背景.
        teachingTip.ShouldConstrainToRootBounds = false;
        teachingTip.Background = null;

        WeakReference<TeachingTip> tipRef = new(teachingTip);
        void onLayoutUpdated(object? _1, object _2)
        {
            if (!tipRef.TryGetTarget(out TeachingTip? tip))
            {
                return;
            }

            if (VisualTreeHelper.GetChildrenCount(tip) == 0)
            {
                return;
            }

            tip.LayoutUpdated -= onLayoutUpdated;
            if (VisualTreeHelper.GetChild(tip, 0) is not FrameworkElement container)
            {
                return;
            }

            if (tip.Target is not null)
            {
                ApplyForTargeted(tip, container);
            }
            else
            {
                ApplyForNonTargeted(tip, container);
            }
        }

        teachingTip.LayoutUpdated += onLayoutUpdated;
    }

    private static void ApplyForNonTargeted(TeachingTip teachingTip, FrameworkElement container)
    {
        if (container.FindName("ContentRootGrid") is Grid contentRootGrid)
        {
            ApplyBody(teachingTip, container, contentRootGrid);
        }
    }

    private static void ApplyForTargeted(TeachingTip teachingTip, FrameworkElement container)
    {
        if (container.FindName("ContentRootGrid") is not Grid contentRootGrid)
        {
            return;
        }

        ApplyBody(teachingTip, container, contentRootGrid);

        if (
            container.FindName("TailOcclusionGrid") is Grid tailOcclusionGrid
            && container.FindName("TailPolygon") is Polygon tailPolygon
        )
        {
            _ = new TargetedTeachingTipAcrylicStyle(
                teachingTip,
                tailOcclusionGrid,
                contentRootGrid,
                tailPolygon
            );
        }
    }

    private static void ApplyBody(
        TeachingTip teachingTip,
        FrameworkElement container,
        Grid contentRootGrid
    )
    {
        if (contentRootGrid.Children.Count > 0 && contentRootGrid.Children[0] is AcrylicVisual)
        {
            return;
        }

        SolidColorBrush transparentBrush = new(Colors.Transparent);
        contentRootGrid.Background = transparentBrush;
        if (container.FindName("HeroContentBorder") is Border heroContentBorder)
        {
            heroContentBorder.Background = transparentBrush;
        }

        if (container.FindName("MainContentPresenter") is ContentPresenter mainContentPresenter)
        {
            mainContentPresenter.Background = transparentBrush;
        }

        AcrylicVisual bodyAcrylic = new();
        bodyAcrylic.BindCornerRadius(contentRootGrid);
        AcrylicGridHelper.SpanGrid(bodyAcrylic, contentRootGrid);
        bodyAcrylic.AttachThemeOwner(teachingTip);

        contentRootGrid.Children.Insert(0, bodyAcrylic);
    }
}
