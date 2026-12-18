using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 跑马灯内部排列面板，隔离双段文本对父容器期望尺寸的影响并支持无缝循环间距.
/// </summary>
public partial class MarqueePanel : Panel
{
    /// <summary>
    /// 排列方向.
    /// </summary>
    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation),
        typeof(Orientation),
        typeof(MarqueePanel),
        new PropertyMetadata(Orientation.Horizontal, OnLayoutPropertyChanged)
    );

    /// <summary>
    /// 循环模式下两段文本之间的间距.
    /// </summary>
    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing),
        typeof(double),
        typeof(MarqueePanel),
        new PropertyMetadata(0d, OnLayoutPropertyChanged)
    );

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count == 0)
        {
            return default;
        }

        bool isHorizontal = Orientation == Orientation.Horizontal;
        Size childConstraint = isHorizontal
            ? new Size(double.PositiveInfinity, availableSize.Height)
            : new Size(availableSize.Width, double.PositiveInfinity);

        foreach (UIElement child in Children)
        {
            child.Measure(childConstraint);
        }

        // 仅依据主文本段上报期望尺寸，并将滚动轴向钳制在可用空间内，避免第二段文本或长文本撑开父容器引发布局循环
        Size primaryDesired = Children[0].DesiredSize;
        if (isHorizontal)
        {
            double width = double.IsInfinity(availableSize.Width)
                ? primaryDesired.Width
                : Math.Min(availableSize.Width, primaryDesired.Width);
            return new Size(width, primaryDesired.Height);
        }

        double height = double.IsInfinity(availableSize.Height)
            ? primaryDesired.Height
            : Math.Min(availableSize.Height, primaryDesired.Height);
        return new Size(primaryDesired.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Children.Count == 0)
        {
            return finalSize;
        }

        bool isHorizontal = Orientation == Orientation.Horizontal;
        double spacing = Math.Max(0d, Spacing);
        double offset = 0d;

        for (int i = 0; i < Children.Count; i++)
        {
            UIElement child = Children[i];
            Size desired = child.DesiredSize;

            if (isHorizontal)
            {
                double height = Math.Max(finalSize.Height, desired.Height);
                child.Arrange(new Rect(offset, 0d, desired.Width, height));
                offset += desired.Width + spacing;
            }
            else
            {
                double width = Math.Max(finalSize.Width, desired.Width);
                child.Arrange(new Rect(0d, offset, width, desired.Height));
                offset += desired.Height + spacing;
            }
        }

        return finalSize;
    }

    private static void OnLayoutPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is MarqueePanel panel)
        {
            panel.InvalidateMeasure();
            panel.InvalidateArrange();
        }
    }
}
