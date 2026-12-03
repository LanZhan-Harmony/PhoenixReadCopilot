using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;

namespace PhoenixReadCopilot.Helpers.Animations;

public class CompositionTransition : DependencyObject
{
    public bool IsValid => Duration.HasTimeSpan && KeySpline is not null;

    public Duration Duration
    {
        get => (Duration)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public static readonly DependencyProperty DurationProperty = DependencyProperty.Register(
        nameof(Duration),
        typeof(Duration),
        typeof(CompositionTransition),
        new PropertyMetadata(default(Duration))
    );

    public KeySpline KeySpline
    {
        get => (KeySpline)GetValue(KeySplineProperty);
        set => SetValue(KeySplineProperty, value);
    }

    public static readonly DependencyProperty KeySplineProperty = DependencyProperty.Register(
        nameof(KeySpline),
        typeof(KeySpline),
        typeof(CompositionTransition),
        new PropertyMetadata(default(KeySpline))
    );

    public CompositionEasingFunction GetEase(Compositor c)
    {
        return Composition.GetCached<CompositionEasingFunction>(c, $"__ctEa{KeySpline}", () =>
        {
            return c.CreateCubicBezierEasingFunction(KeySpline);
        });
    }
}
