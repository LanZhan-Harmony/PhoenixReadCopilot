using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace PhoenixReadCopilot.Helpers.AcrylicHelpers;

internal enum TeachingTipTailSide
{
    Top,
    Right,
    Bottom,
    Left,
}

internal readonly record struct TeachingTipTail(
    TeachingTipTailSide Side,
    Point Apex,
    Point Base0,
    Point Base1
)
{
    public static TeachingTipTail FromPolygon(
        Polygon tailPolygon,
        UIElement relativeTo,
        Rect bodyOutline
    )
    {
        PointCollection points = tailPolygon.Points;
        GeneralTransform transform = tailPolygon.TransformToVisual(relativeTo);
        Span<Point> triangle =
        [
            transform.TransformPoint(points[0]),
            transform.TransformPoint(points[1]),
            transform.TransformPoint(points[2]),
        ];

        float left = (float)bodyOutline.X;
        float top = (float)bodyOutline.Y;
        float right = (float)(bodyOutline.X + bodyOutline.Width);
        float bottom = (float)(bodyOutline.Y + bodyOutline.Height);

        float maxDistance = float.NegativeInfinity;
        TeachingTipTailSide side = TeachingTipTailSide.Top;
        Point apex = default;
        Point base0 = default;
        Point base1 = default;

        for (int i = 0; i < 3; i++)
        {
            Point corner = triangle[i];
            ReadOnlySpan<float> distances =
            [
                top - (float)corner.Y,
                (float)corner.X - right,
                (float)corner.Y - bottom,
                left - (float)corner.X,
            ];

            for (int s = 0; s < 4; s++)
            {
                if (distances[s] > maxDistance)
                {
                    maxDistance = distances[s];
                    side = (TeachingTipTailSide)s;
                    apex = corner;
                    base0 = triangle[(i + 1) % 3];
                    base1 = triangle[(i + 2) % 3];
                }
            }
        }

        bool isHorizontal = side is TeachingTipTailSide.Top or TeachingTipTailSide.Bottom;
        float sideLine = side switch
        {
            TeachingTipTailSide.Top => top,
            TeachingTipTailSide.Right => right,
            TeachingTipTailSide.Bottom => bottom,
            _ => left,
        };

        base0 = AlignBasePoint(base0, apex, sideLine, isHorizontal, left, top, right, bottom);
        base1 = AlignBasePoint(base1, apex, sideLine, isHorizontal, left, top, right, bottom);

        bool isClockwise = side switch
        {
            TeachingTipTailSide.Top => base0.X < base1.X,
            TeachingTipTailSide.Right => base0.Y < base1.Y,
            TeachingTipTailSide.Bottom => base0.X > base1.X,
            _ => base0.Y > base1.Y,
        };

        if (!isClockwise)
        {
            (base0, base1) = (base1, base0);
        }

        return new TeachingTipTail(side, apex, base0, base1);
    }

    private static Point AlignBasePoint(
        Point point,
        Point apex,
        float sideLine,
        bool isHorizontal,
        float left,
        float top,
        float right,
        float bottom
    )
    {
        double apexToSide = isHorizontal ? sideLine - apex.Y : sideLine - apex.X;
        double apexToPoint = isHorizontal ? point.Y - apex.Y : point.X - apex.X;
        double t = apexToPoint == 0 ? 0 : apexToSide / apexToPoint;
        double alignedX = apex.X + (point.X - apex.X) * t;
        double alignedY = apex.Y + (point.Y - apex.Y) * t;

        return isHorizontal
            ? new Point(Math.Clamp(alignedX, left, right), sideLine)
            : new Point(sideLine, Math.Clamp(alignedY, top, bottom));
    }
}

internal readonly record struct TeachingTipOutline(
    Rect Body,
    CornerRadius CornerRadius,
    TeachingTipTail Tail,
    float StrokeThickness,
    Rect BodyAcrylic
)
{
    public Geometry CreateGeometry()
    {
        (Point Start, Point End)[] sideRanges = GetSideRanges();
        int currentSideIndex = (int)Tail.Side;
        CornerRadius cornerRadius = CornerRadius;
        int IthSide(int i) => (currentSideIndex + i) % 4;

        PathSegment CornerTo(int i)
        {
            TeachingTipTailSide prevSide = (TeachingTipTailSide)IthSide(i - 1);
            double radius = CornerRadiusAfterSide(cornerRadius, prevSide);
            Point point = sideRanges[IthSide(i)].Start;
            return radius == 0
                ? new LineSegment { Point = point }
                : new ArcSegment
                {
                    Point = point,
                    Size = new Size(radius, radius),
                    SweepDirection = SweepDirection.Clockwise,
                };
        }

        PathFigure figure = new() { IsClosed = true, StartPoint = Tail.Base0 };
        figure.Segments.Add(new LineSegment { Point = Tail.Apex });
        figure.Segments.Add(new LineSegment { Point = Tail.Base1 });
        figure.Segments.Add(new LineSegment { Point = sideRanges[currentSideIndex].End });
        figure.Segments.Add(CornerTo(1));
        figure.Segments.Add(new LineSegment { Point = sideRanges[IthSide(1)].End });
        figure.Segments.Add(CornerTo(2));
        figure.Segments.Add(new LineSegment { Point = sideRanges[IthSide(2)].End });
        figure.Segments.Add(CornerTo(3));
        figure.Segments.Add(new LineSegment { Point = sideRanges[IthSide(3)].End });
        figure.Segments.Add(CornerTo(4));

        PathGeometry geometry = new();
        geometry.Figures.Add(figure);
        return geometry;
    }

    public Rect CreateClip()
    {
        const double antialiasingMargin = 1.0;
        double tailLeft =
            Math.Min(Tail.Apex.X, Math.Min(Tail.Base0.X, Tail.Base1.X)) - antialiasingMargin;
        double tailTop =
            Math.Min(Tail.Apex.Y, Math.Min(Tail.Base0.Y, Tail.Base1.Y)) - antialiasingMargin;
        double tailRight =
            Math.Max(Tail.Apex.X, Math.Max(Tail.Base0.X, Tail.Base1.X)) + antialiasingMargin;
        double tailBottom =
            Math.Max(Tail.Apex.Y, Math.Max(Tail.Base0.Y, Tail.Base1.Y)) + antialiasingMargin;

        static Rect FromSides(double left, double top, double right, double bottom) =>
            new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

        return Tail.Side switch
        {
            TeachingTipTailSide.Top => FromSides(
                tailLeft,
                tailTop,
                tailRight,
                BodyAcrylic.Y + antialiasingMargin
            ),
            TeachingTipTailSide.Right => FromSides(
                BodyAcrylic.X + BodyAcrylic.Width - antialiasingMargin,
                tailTop,
                tailRight,
                tailBottom
            ),
            TeachingTipTailSide.Bottom => FromSides(
                tailLeft,
                BodyAcrylic.Y + BodyAcrylic.Height - antialiasingMargin,
                tailRight,
                tailBottom
            ),
            _ => FromSides(tailLeft, tailTop, BodyAcrylic.X + antialiasingMargin, tailBottom),
        };
    }

    private static double CornerRadiusAfterSide(
        CornerRadius cornerRadius,
        TeachingTipTailSide side
    ) =>
        side switch
        {
            TeachingTipTailSide.Top => cornerRadius.TopRight,
            TeachingTipTailSide.Right => cornerRadius.BottomRight,
            TeachingTipTailSide.Bottom => cornerRadius.BottomLeft,
            _ => cornerRadius.TopLeft,
        };

    private (Point Start, Point End)[] GetSideRanges()
    {
        double left = Body.X;
        double top = Body.Y;
        double right = Body.X + Body.Width;
        double bottom = Body.Y + Body.Height;

        return
        [
            (
                new Point(left + CornerRadius.TopLeft, top),
                new Point(right - CornerRadius.TopRight, top)
            ),
            (
                new Point(right, top + CornerRadius.TopRight),
                new Point(right, bottom - CornerRadius.BottomRight)
            ),
            (
                new Point(right - CornerRadius.BottomRight, bottom),
                new Point(left + CornerRadius.BottomLeft, bottom)
            ),
            (
                new Point(left, bottom - CornerRadius.BottomLeft),
                new Point(left, top + CornerRadius.TopLeft)
            ),
        ];
    }
}

/// <summary>
/// 为带指向箭头的 <see cref="TeachingTip"/> 绘制一体化亚克力尾部与描边.
/// </summary>
internal sealed class TargetedTeachingTipAcrylicStyle
{
    private readonly WeakReference<Microsoft.UI.Xaml.Shapes.Path> _outlinePathRef;
    private readonly WeakReference<Canvas> _tailCanvasRef;
    private readonly WeakReference<AcrylicVisual> _tailAcrylicVisualRef;
    private readonly WeakReference<Grid> _tailOcclusionGridRef;
    private readonly WeakReference<Grid> _contentRootGridRef;
    private readonly WeakReference<Polygon> _tailPolygonRef;
    private TeachingTipOutline? _lastOutline;

    public TargetedTeachingTipAcrylicStyle(
        TeachingTip teachingTip,
        Grid tailOcclusionGrid,
        Grid contentRootGrid,
        Polygon tailPolygon
    )
    {
        contentRootGrid.BorderBrush = new SolidColorBrush(Colors.Transparent);
        tailPolygon.Opacity = 0;

        Microsoft.UI.Xaml.Shapes.Path outline = new() { IsHitTestVisible = false };
        outline.SetBinding(
            Shape.StrokeProperty,
            new Binding
            {
                Source = teachingTip,
                Path = new PropertyPath(nameof(Control.BorderBrush)),
            }
        );

        Canvas outlineCanvas = new() { IsHitTestVisible = false };
        outlineCanvas.Children.Add(outline);
        AcrylicGridHelper.SpanGrid(outlineCanvas, tailOcclusionGrid);

        AcrylicVisual tailAcrylicVisual = CreateRotatedTailAcrylicVisual();
        tailAcrylicVisual.AttachThemeOwner(teachingTip);

        Canvas tailCanvas = new() { IsHitTestVisible = false };
        AcrylicGridHelper.SpanGrid(tailCanvas, tailOcclusionGrid);
        tailCanvas.Children.Add(tailAcrylicVisual);

        tailOcclusionGrid.Children.Add(tailCanvas);
        tailOcclusionGrid.Children.Add(outlineCanvas);

        _outlinePathRef = new WeakReference<Microsoft.UI.Xaml.Shapes.Path>(outline);
        _tailCanvasRef = new WeakReference<Canvas>(tailCanvas);
        _tailAcrylicVisualRef = new WeakReference<AcrylicVisual>(tailAcrylicVisual);
        _tailOcclusionGridRef = new WeakReference<Grid>(tailOcclusionGrid);
        _contentRootGridRef = new WeakReference<Grid>(contentRootGrid);
        _tailPolygonRef = new WeakReference<Polygon>(tailPolygon);

        OnLayoutChanged();
        tailOcclusionGrid.LayoutUpdated += (_, _) => OnLayoutChanged();
    }

    private static AcrylicVisual CreateRotatedTailAcrylicVisual()
    {
        return new AcrylicVisual
        {
            IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new CompositeTransform { Rotation = 45 },
        };
    }

    private void OnLayoutChanged()
    {
        if (
            !_tailOcclusionGridRef.TryGetTarget(out Grid? tailOcclusionGrid)
            || !tailOcclusionGrid.IsLoaded
            || !_tailPolygonRef.TryGetTarget(out Polygon? tailPolygon)
            || !_contentRootGridRef.TryGetTarget(out Grid? contentRootGrid)
        )
        {
            return;
        }

        float width = (float)contentRootGrid.ActualWidth;
        float height = (float)contentRootGrid.ActualHeight;
        if (width <= 0 || height <= 0 || tailPolygon.Points.Count < 3)
        {
            return;
        }

        Thickness borderThickness = contentRootGrid.BorderThickness;
        float strokeThickness = (float)
            Math.Max(
                Math.Max(borderThickness.Left, borderThickness.Top),
                Math.Max(
                    Math.Max(borderThickness.Right, borderThickness.Bottom),
                    tailPolygon.StrokeThickness
                )
            );

        float halfStroke = strokeThickness / 2f;
        Rect bodyRect = contentRootGrid
            .TransformToVisual(tailOcclusionGrid)
            .TransformBounds(new Rect(0, 0, width, height));
        Rect bodyOutline = InsetRect(bodyRect, halfStroke);

        TeachingTipOutline outline = new(
            bodyOutline,
            InsetCornerRadius(contentRootGrid.CornerRadius, halfStroke),
            TeachingTipTail.FromPolygon(tailPolygon, tailOcclusionGrid, bodyOutline),
            strokeThickness,
            InsetRect(bodyRect, borderThickness)
        );

        if (_lastOutline == outline)
        {
            return;
        }

        _lastOutline = outline;
        if (_outlinePathRef.TryGetTarget(out Microsoft.UI.Xaml.Shapes.Path? outlinePath))
        {
            outlinePath.StrokeThickness = outline.StrokeThickness;
            outlinePath.Data = outline.CreateGeometry();
        }

        ResizeAndTranslateTailAcrylic(outline);
    }

    private void ResizeAndTranslateTailAcrylic(TeachingTipOutline outline)
    {
        if (
            !_tailCanvasRef.TryGetTarget(out Canvas? tailCanvas)
            || !_tailAcrylicVisualRef.TryGetTarget(out AcrylicVisual? tailAcrylicVisual)
        )
        {
            return;
        }

        double size =
            2
            * Math.Sqrt(
                Math.Pow(outline.Tail.Base0.X - outline.Tail.Apex.X, 2)
                    + Math.Pow(outline.Tail.Base0.Y - outline.Tail.Apex.Y, 2)
            );

        tailAcrylicVisual.Width = size;
        tailAcrylicVisual.Height = size;

        double centerX = outline.Tail.Base0.X + outline.Tail.Base1.X - outline.Tail.Apex.X;
        double centerY = outline.Tail.Base0.Y + outline.Tail.Base1.Y - outline.Tail.Apex.Y;

        if (tailAcrylicVisual.RenderTransform is CompositeTransform transform)
        {
            transform.TranslateX = centerX - size / 2;
            transform.TranslateY = centerY - size / 2;
        }

        tailCanvas.Clip = new RectangleGeometry { Rect = outline.CreateClip() };
    }

    private static CornerRadius InsetCornerRadius(CornerRadius radius, float halfStroke) =>
        new(
            Math.Max(0, radius.TopLeft - halfStroke),
            Math.Max(0, radius.TopRight - halfStroke),
            Math.Max(0, radius.BottomRight - halfStroke),
            Math.Max(0, radius.BottomLeft - halfStroke)
        );

    private static Rect InsetRect(Rect rect, float halfStroke) =>
        new(
            rect.X + halfStroke,
            rect.Y + halfStroke,
            Math.Max(0, rect.Width - 2 * halfStroke),
            Math.Max(0, rect.Height - 2 * halfStroke)
        );

    private static Rect InsetRect(Rect rect, Thickness borderThickness) =>
        new(
            rect.X + borderThickness.Left,
            rect.Y + borderThickness.Top,
            Math.Max(0, rect.Width - borderThickness.Left - borderThickness.Right),
            Math.Max(0, rect.Height - borderThickness.Top - borderThickness.Bottom)
        );
}
