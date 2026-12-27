using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.Helpers;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Components;

public partial class UXRadioButtons : RadioButtons
{
    public event TypedEventHandler<
        UXRadioButtons,
        ItemsRepeaterElementPreparedEventArgs
    >? ElementPrepared;

    private ItemsRepeater? _innerRepeater;

    private Vector2 _prevPoint = Vector2.Zero;

    public static double GetColumnSpacing(DependencyObject obj) =>
        (double)obj.GetValue(ColumnSpacingProperty);

    public static void SetColumnSpacing(DependencyObject obj, double value) =>
        obj.SetValue(ColumnSpacingProperty, value);

    public static readonly DependencyProperty ColumnSpacingProperty =
        DependencyProperty.RegisterAttached(
            "ColumnSpacing",
            typeof(double),
            typeof(UXRadioButtons),
            new PropertyMetadata(0.0d, OnLayoutSpacingChanged)
        );

    public static double GetRowSpacing(DependencyObject obj) =>
        (double)obj.GetValue(RowSpacingProperty);

    public static void SetRowSpacing(DependencyObject obj, double value) =>
        obj.SetValue(RowSpacingProperty, value);

    public static readonly DependencyProperty RowSpacingProperty =
        DependencyProperty.RegisterAttached(
            "RowSpacing",
            typeof(double),
            typeof(UXRadioButtons),
            new PropertyMetadata(0.0d, OnLayoutSpacingChanged)
        );

    public static DataTemplate GetLayoutTemplate(DependencyObject obj) =>
        (DataTemplate)obj.GetValue(LayoutTemplateProperty);

    public static void SetLayoutTemplate(DependencyObject obj, DataTemplate value) =>
        obj.SetValue(LayoutTemplateProperty, value);

    public static readonly DependencyProperty LayoutTemplateProperty =
        DependencyProperty.RegisterAttached(
            "LayoutTemplate",
            typeof(DataTemplate),
            typeof(UXRadioButtons),
            new PropertyMetadata(null, OnLayoutTemplateChanged)
        );

    public UXRadioButtons()
    {
        DefaultStyleKey = typeof(RadioButtons);
        Loaded += UXRadioButtons_Loaded;
        RegisterPropertyChangedCallback(MaxColumnsProperty, (_, _) =>
            SyncLayoutProperties(_innerRepeater?.Layout)
        );
        RegisterPropertyChangedCallback(SelectorVisualElement.ElementProperty, (_, _) =>
            UpdateSelectorVisualState()
        );
    }

    private void UXRadioButtons_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateSelectorVisualState();
        if (SelectorVisualElement.GetElement(this) is not { } selector)
        {
            return;
        }

        selector.MoveTo(
            this.GetFirstLevelDescendantsOfType<RadioButton>()
                .FirstOrDefault(r => r.IsChecked.HasValue && r.IsChecked.Value),
            this
        );
    }

    private void UpdateSelectorVisualState()
    {
        VisualStateManager.GoToState(
            this,
            SelectorVisualElement.GetElement(this) is not null
                ? "SelectorState"
                : "NoSelectorState",
            false
        );
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        UpdateSelectorVisualState();
        _innerRepeater?.ElementPrepared -= OnElementPrepared;
        _innerRepeater = null;

        if (GetTemplateChild("InnerRepeater") is ItemsRepeater repeater)
        {
            repeater.ElementPrepared -= OnElementPrepared;
            repeater.ElementPrepared += OnElementPrepared;

            _innerRepeater = repeater;
            SyncLayoutProperties(repeater.Layout);
        }

        AddHandler(
            PointerPressedEvent,
            new PointerEventHandler(UXRadioButtons_PointerPressed),
            true
        );

        AddHandler(
            PointerReleasedEvent,
            new PointerEventHandler(UXRadioButtons_PointerReleased),
            true
        );
    }

    private void OnElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        ElementPrepared?.Invoke(this, args);

        if (args.Element is { } element)
        {
            element.PointerEntered -= Element_PointerEntered;
            element.PointerEntered += Element_PointerEntered;

            element.PointerExited -= Element_PointerExited;
            element.PointerExited += Element_PointerExited;

            if (element is RadioButton rb)
            {
                rb.Tapped -= Rb_Tapped;
                rb.Tapped += Rb_Tapped;
            }
        }
    }

    private void SyncLayoutProperties(Layout? layout)
    {
        if (layout is ColumnMajorUniformToLargestGridLayout gridLayout)
        {
            gridLayout.MaxColumns = MaxColumns;
            gridLayout.ColumnSpacing = GetColumnSpacing(this);
            gridLayout.RowSpacing = GetRowSpacing(this);
        }
        else if (layout is UniformGridLayout uniformLayout)
        {
            if (MaxColumns > 0)
            {
                uniformLayout.MaximumRowsOrColumns = MaxColumns;
            }

            uniformLayout.MinColumnSpacing = GetColumnSpacing(this);
            uniformLayout.MinRowSpacing = GetRowSpacing(this);
        }
    }

    private static void OnLayoutSpacingChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is UXRadioButtons radioButtons)
        {
            radioButtons.SyncLayoutProperties(radioButtons._innerRepeater?.Layout);
        }
    }

    private static UXRadioButtons? FindParentUXRadioButtons(DependencyObject child) =>
        child.GetFirstAncestorOfType<UXRadioButtons>();

    private static void OnLayoutTemplateChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is ItemsRepeater repeater)
        {
            if (e.NewValue is DataTemplate t && t.LoadContent() is Layout l)
            {
                repeater.Layout = l;
                if (FindParentUXRadioButtons(repeater) is { } owner)
                {
                    owner.SyncLayoutProperties(l);
                }
            }
            else
            {
                repeater.Layout = null;
            }
        }
    }

    // TODO : Handle PointerOver if selection changes by ScrollWheel

    //------------------------------------------------------
    //
    // Drag Handling
    //
    //------------------------------------------------------

    private void UXRadioButtons_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        PointerMoved -= UXRadioButtons_PointerMoved;
        ReleasePointerCaptures();

        if (SelectorVisualElement.GetElement(this) is not { } selector)
        {
            return;
        }

        // Renable auto-animate
        selector.EndMove();

        // see if our selection has changed
        HandleIntersect(selector);
    }

    private void UXRadioButtons_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (SelectorVisualElement.GetElement(this) is not { } selector)
        {
            return;
        }

        // disable auto-animate
        selector.StartMove();

        _prevPoint = e.GetCurrentPoint(this).Position.ToVector2();
        CapturePointer(e.Pointer);
        PointerMoved -= UXRadioButtons_PointerMoved;
        PointerMoved += UXRadioButtons_PointerMoved;
    }

    private void UXRadioButtons_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (SelectorVisualElement.GetElement(this) is not { } selector)
        {
            return;
        }

        // get current point
        Vector2 point = e.GetCurrentPoint(this).Position.ToVector2();

        // move container by delta
        selector.Move(point - _prevPoint);

        // store current point for next delta calculation
        _prevPoint = point;
    }

    private void HandleIntersect(SelectorVisualElement selector)
    {
        Rect bounds = selector.GetBounds();

        Rect match = Rect.Empty;
        int i = 0;
        int index = 0;
        RadioButton[] radios = [.. this.GetFirstLevelDescendantsOfType<RadioButton>()];
        Orientation orientation = selector.Orientation;
        foreach (RadioButton? rb in radios)
        {
            Rect intersect = GetIntersection(rb.GetBoundingRect(this), bounds);
            if (intersect != Rect.Empty)
            {
                if (
                    match == Rect.Empty
                    || (
                        orientation == Orientation.Horizontal
                            ? match.Width < intersect.Width
                            : match.Height < intersect.Height
                    )
                )
                {
                    match = intersect;
                    index = i;
                }
            }
            i++;
        }

        if (match != Rect.Empty)
        {
            if (SelectedIndex != index)
            {
                SelectedIndex = index;
            }
            else
            {
                selector.RadioMoveTo(this, index);
            }
        }
    }

    /// <summary>
    /// Calculates the intersection region of two rectangles
    /// </summary>
    /// <param name="rect1">The first rectangle</param>
    /// <param name="rect2">The second rectangle</param>
    /// <returns>A rectangle representing the intersection region, or an empty rectangle if there is no intersection</returns>
    public static Rect GetIntersection(Rect rect1, Rect rect2)
    {
        double left = Math.Max(rect1.X, rect2.X);
        double top = Math.Max(rect1.Y, rect2.Y);
        double right = Math.Min(rect1.X + rect1.Width, rect2.X + rect2.Width);
        double bottom = Math.Min(rect1.Y + rect1.Height, rect2.Y + rect2.Height);

        if (right >= left && bottom >= top)
        {
            return new Rect(left, top, right - left, bottom - top);
        }
        return Rect.Empty;
    }

    //------------------------------------------------------
    //
    // PointerOver animation handling
    //
    //------------------------------------------------------

    private void Rb_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_innerRepeater is not null)
        {
            SetPointerOver();
        }
    }

    private void Element_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (
            _innerRepeater is not null
            && _innerRepeater.GetElementIndex(sender as UIElement) == SelectedIndex
        )
        {
            SetPointerOver();
        }
    }

    private void Element_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (
            _innerRepeater is not null
            && _innerRepeater.GetElementIndex(sender as UIElement) == SelectedIndex
        )
        {
            SetPointerExited();
        }
    }

    private void SetPointerOver()
    {
        if (SelectorVisualElement.GetElement(this) is not { } selector)
        {
            return;
        }

        selector.SetState(SelectorInteractionState.PointerOver);
    }

    private void SetPointerExited()
    {
        if (SelectorVisualElement.GetElement(this) is not { } selector)
        {
            return;
        }

        selector.SetState(SelectorInteractionState.None);
    }
}
