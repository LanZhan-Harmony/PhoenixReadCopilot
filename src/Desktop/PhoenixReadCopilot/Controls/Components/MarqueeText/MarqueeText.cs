using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media.Animation;
using PhoenixReadCopilot.Helpers.Animations;
using Windows.Foundation;
using Windows.UI.Text;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// A Control that displays Text in a Marquee style.
/// </summary>
[TemplatePart(Name = MarqueeContainerPartName, Type = typeof(Panel))]
[TemplatePart(Name = MarqueePanelPartName, Type = typeof(MarqueePanel))]
[TemplatePart(Name = Segment1PartName, Type = typeof(FrameworkElement))]
[TemplatePart(Name = Segment2PartName, Type = typeof(FrameworkElement))]
[TemplateVisualState(GroupName = DirectionVisualStateGroupName, Name = LeftwardsVisualStateName)]
[TemplateVisualState(GroupName = DirectionVisualStateGroupName, Name = RightwardsVisualStateName)]
[TemplateVisualState(GroupName = DirectionVisualStateGroupName, Name = UpwardsVisualStateName)]
[TemplateVisualState(GroupName = DirectionVisualStateGroupName, Name = DownwardsVisualStateName)]
[TemplateVisualState(GroupName = BehaviorVisualStateGroupName, Name = TickerVisualStateName)]
[TemplateVisualState(GroupName = BehaviorVisualStateGroupName, Name = LoopingVisualStateName)]
[TemplateVisualState(GroupName = BehaviorVisualStateGroupName, Name = BouncingVisualStateName)]
[ContentProperty(Name = nameof(Text))]
public partial class MarqueeText : Control
{
    private const string MarqueeContainerPartName = "MarqueeContainer";
    private const string MarqueePanelPartName = "MarqueePanel";
    private const string Segment1PartName = "Segment1";
    private const string Segment2PartName = "Segment2";

    private const string DirectionVisualStateGroupName = "DirectionStateGroup";
    private const string LeftwardsVisualStateName = "Leftwards";
    private const string RightwardsVisualStateName = "Rightwards";
    private const string UpwardsVisualStateName = "Upwards";
    private const string DownwardsVisualStateName = "Downwards";

    private const string BehaviorVisualStateGroupName = "BehaviorStateGroup";
    private const string TickerVisualStateName = "Ticker";
    private const string LoopingVisualStateName = "Looping";
    private const string BouncingVisualStateName = "Bouncing";

    private const double SizeTolerance = 0.5;

    private Panel? _marqueeContainer;
    private MarqueePanel? _marqueePanel;
    private FrameworkElement? _segment1;
    private FrameworkElement? _segment2;
    private Visual? _marqueePanelVisual;
    private CompositionScopedBatch? _activeBatch;

    private Size _lastContainerSize;
    private Size _lastSegmentSize;
    private bool _eventsAttached;
    private bool _isPlaying;
    private bool _wantsToRun;
    private bool _isInViewport = true;
    private bool _isUpdateScheduled;
    private bool _pendingResume;

    /// <summary>
    /// Gets or sets the text being displayed in Marquee.
    /// </summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(MarqueeText),
        new PropertyMetadata(null, OnAnimationPropertyChanged)
    );

    /// <summary>
    /// Gets or sets the speed the text moves in the Marquee.
    /// </summary>
    public double Speed
    {
        get => (double)GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    public static readonly DependencyProperty SpeedProperty = DependencyProperty.Register(
        nameof(Speed),
        typeof(double),
        typeof(MarqueeText),
        new PropertyMetadata(32d, OnAnimationPropertyChanged)
    );

    /// <summary>
    /// Gets or sets a value indicating whether or not the marquee scroll repeats.
    /// </summary>
    public RepeatBehavior RepeatBehavior
    {
        get => (RepeatBehavior)GetValue(RepeatBehaviorProperty);
        set => SetValue(RepeatBehaviorProperty, value);
    }

    public static readonly DependencyProperty RepeatBehaviorProperty = DependencyProperty.Register(
        nameof(RepeatBehavior),
        typeof(RepeatBehavior),
        typeof(MarqueeText),
        new PropertyMetadata(new RepeatBehavior(1), OnAnimationPropertyChanged)
    );

    /// <summary>
    /// Gets or sets the marquee behavior.
    /// </summary>
    public MarqueeBehavior Behavior
    {
        get => (MarqueeBehavior)GetValue(BehaviorProperty);
        set => SetValue(BehaviorProperty, value);
    }

    public static readonly DependencyProperty BehaviorProperty = DependencyProperty.Register(
        nameof(Behavior),
        typeof(MarqueeBehavior),
        typeof(MarqueeText),
        new PropertyMetadata(MarqueeBehavior.Ticker, OnBehaviorPropertyChanged)
    );

    /// <summary>
    /// Gets or sets the marquee scroll direction.
    /// </summary>
    public MarqueeDirection Direction
    {
        get => (MarqueeDirection)GetValue(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    public static readonly DependencyProperty DirectionProperty = DependencyProperty.Register(
        nameof(Direction),
        typeof(MarqueeDirection),
        typeof(MarqueeText),
        new PropertyMetadata(MarqueeDirection.Left, OnDirectionPropertyChanged)
    );

    /// <summary>
    /// Gets or sets a value that indicates what decorations are applied to the text.
    /// </summary>
    public TextDecorations TextDecorations
    {
        get => (TextDecorations)GetValue(TextDecorationsProperty);
        set => SetValue(TextDecorationsProperty, value);
    }

    public static readonly DependencyProperty TextDecorationsProperty = DependencyProperty.Register(
        nameof(TextDecorations),
        typeof(TextDecorations),
        typeof(MarqueeText),
        new PropertyMetadata(TextDecorations.None)
    );

    /// <summary>
    /// Event raised when the Marquee begins scrolling.
    /// </summary>
    public event EventHandler? MarqueeBegan;

    /// <summary>
    /// Event raised when the Marquee stops scrolling for any reason.
    /// </summary>
    public event EventHandler? MarqueeStopped;

    /// <summary>
    /// Event raised when the Marquee completes scrolling.
    /// </summary>
    public event EventHandler? MarqueeCompleted;

    private bool IsTicker => Behavior == MarqueeBehavior.Ticker;

    private bool IsLooping => Behavior == MarqueeBehavior.Looping;

    private bool IsBouncing => Behavior == MarqueeBehavior.Bouncing;

    private bool IsDirectionHorizontal =>
        Direction is MarqueeDirection.Left or MarqueeDirection.Right;

    private bool IsDirectionInverse => Direction is MarqueeDirection.Up or MarqueeDirection.Right;

    public MarqueeText()
    {
        DefaultStyleKey = typeof(MarqueeText);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        EffectiveViewportChanged += OnEffectiveViewportChanged;
    }

    /// <inheritdoc/>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        DetachTemplateEvents();
        StopAnimationInternal(fireStoppedEvent: false);

        _marqueeContainer = (Panel)GetTemplateChild(MarqueeContainerPartName);
        _marqueePanel = (MarqueePanel)GetTemplateChild(MarqueePanelPartName);
        _segment1 = (FrameworkElement)GetTemplateChild(Segment1PartName);
        _segment2 = (FrameworkElement)GetTemplateChild(Segment2PartName);

        // 使用 Composition InsetClip 按容器边界裁剪，避免 SizeChanged 中反复重建 RectangleGeometry
        Composition.ClipToBounds(_marqueeContainer);

        _marqueePanel.EnableCompositionTranslation();
        _marqueePanelVisual = _marqueePanel.GetElementVisual();

        _lastContainerSize = default;
        _lastSegmentSize = default;

        VisualStateManager.GoToState(this, GetVisualStateName(Direction), false);
        VisualStateManager.GoToState(this, GetVisualStateName(Behavior), false);

        AttachTemplateEvents();

        if (IsLoaded && _wantsToRun)
        {
            ScheduleAnimationUpdate(resume: false);
        }
    }

    /// <summary>
    /// Begins the Marquee animation if not running.
    /// </summary>
    public void StartMarquee()
    {
        _wantsToRun = true;
        UpdateAnimation(resume: _isPlaying);
    }

    /// <summary>
    /// Stops the Marquee animation.
    /// </summary>
    public void StopMarquee()
    {
        _wantsToRun = false;
        StopAnimationInternal(fireStoppedEvent: _isPlaying);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachTemplateEvents();

        if (_wantsToRun)
        {
            ScheduleAnimationUpdate(resume: false);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachTemplateEvents();
        _isUpdateScheduled = false;
        StopAnimationInternal(fireStoppedEvent: _isPlaying);
    }

    private void OnEffectiveViewportChanged(
        FrameworkElement sender,
        EffectiveViewportChangedEventArgs args
    )
    {
        bool inViewport = args.EffectiveViewport.Width > 0 && args.EffectiveViewport.Height > 0;
        if (_isInViewport == inViewport)
        {
            return;
        }

        _isInViewport = inViewport;
        if (!inViewport)
        {
            // 滑出视口或进入 ItemsRepeater 回收池时停止 Composition 动画，保留 _wantsToRun 以便回到视口时自动恢复
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
        }
        else if (_wantsToRun && IsLoaded)
        {
            ScheduleAnimationUpdate(resume: false);
        }
    }

    private void AttachTemplateEvents()
    {
        if (_eventsAttached || _marqueeContainer is null || _segment1 is null)
        {
            return;
        }

        _marqueeContainer.SizeChanged += Container_SizeChanged;
        _segment1.SizeChanged += Segment1_SizeChanged;
        _eventsAttached = true;
    }

    private void DetachTemplateEvents()
    {
        if (!_eventsAttached)
        {
            return;
        }

        _marqueeContainer?.SizeChanged -= Container_SizeChanged;
        _segment1?.SizeChanged -= Segment1_SizeChanged;
        _eventsAttached = false;
    }

    private void Container_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0 || e.NewSize.Height <= 0)
        {
            return;
        }

        if (IsSizeClose(e.NewSize, _lastContainerSize))
        {
            return;
        }

        _lastContainerSize = e.NewSize;
        _wantsToRun = true;
        ScheduleAnimationUpdate(resume: _isPlaying);
    }

    private void Segment1_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0 || e.NewSize.Height <= 0)
        {
            return;
        }

        if (IsSizeClose(e.NewSize, _lastSegmentSize))
        {
            return;
        }

        _lastSegmentSize = e.NewSize;
        if (_wantsToRun)
        {
            ScheduleAnimationUpdate(resume: false);
        }
    }

    private void ScheduleAnimationUpdate(bool resume)
    {
        if (!_isUpdateScheduled)
        {
            _pendingResume = resume;
            _isUpdateScheduled = true;

            DispatcherQueue? queue = DispatcherQueue;
            if (
                queue is null
                || !queue.TryEnqueue(DispatcherQueuePriority.Normal, RunScheduledUpdate)
            )
            {
                _isUpdateScheduled = false;
            }
        }
        else
        {
            _pendingResume &= resume;
        }
    }

    private void RunScheduledUpdate()
    {
        _isUpdateScheduled = false;
        if (!IsLoaded)
        {
            return;
        }

        UpdateAnimation(_pendingResume);
    }

    private bool UpdateAnimation(bool resume)
    {
        if (
            _marqueeContainer is null
            || _marqueePanel is null
            || _marqueePanelVisual is null
            || _segment1 is null
            || _segment2 is null
        )
        {
            return false;
        }

        if (!_wantsToRun || !IsLoaded || !_isInViewport)
        {
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
            return false;
        }

        double containerSize = IsDirectionHorizontal
            ? _marqueeContainer.ActualWidth
            : _marqueeContainer.ActualHeight;
        double segmentSize = IsDirectionHorizontal ? _segment1.ActualWidth : _segment1.ActualHeight;

        if (containerSize <= 0 || segmentSize <= 0)
        {
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
            return false;
        }

        if (IsLooping && segmentSize <= containerSize)
        {
            // 循环模式下容器足以容纳整段文本，仅暂停播放但保留 _wantsToRun，避免容器回收到长文本时无法自动恢复
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
            return false;
        }

        double loopSpacing = IsLooping ? Math.Max(0d, _marqueePanel.Spacing) : 0d;
        double start = IsTicker ? containerSize : 0d;
        double end = IsBouncing ? containerSize - segmentSize : -(segmentSize + loopSpacing);

        double distance = Math.Abs(start - end);
        if (
            distance <= SizeTolerance
            || Speed <= 0
            || double.IsNaN(Speed)
            || double.IsInfinity(Speed)
        )
        {
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
            return false;
        }

        if (IsDirectionInverse)
        {
            (start, end) = (end, start);
        }

        TimeSpan legDuration = TimeSpan.FromSeconds(distance / Speed);
        TimeSpan animationDuration = IsBouncing
            ? TimeSpan.FromTicks(legDuration.Ticks * 2)
            : legDuration;
        if (animationDuration <= TimeSpan.Zero)
        {
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
            return false;
        }

        bool isForever = RepeatBehavior == RepeatBehavior.Forever;
        int iterationCount = isForever ? 0 : ResolveIterationCount(animationDuration);
        if (!isForever && iterationCount <= 0)
        {
            StopAnimationInternal(fireStoppedEvent: _isPlaying);
            return false;
        }

        float previousProgress = 0f;
        if (resume && _isPlaying)
        {
            previousProgress = _marqueePanelVisual
                .TryGetAnimationController(CompositionFactory.TRANSLATION)
                ?.Progress
                ?? 0f;
        }

        bool wasPlaying = _isPlaying;

        // 仅控制 Opacity，不修改 Visibility，杜绝触发布局重测
        _segment2.Opacity = IsLooping ? 1d : 0d;

        DetachBatch();
        _marqueePanelVisual.StopAnimation(CompositionFactory.TRANSLATION);

        Vector3KeyFrameAnimation animation = CreateMarqueeCompositionAnimation(
            _marqueePanelVisual,
            start,
            end,
            animationDuration,
            isForever,
            iterationCount
        );

        if (isForever)
        {
            _marqueePanelVisual.StartAnimation(animation);
        }
        else
        {
            CompositionScopedBatch batch = _marqueePanelVisual.Compositor.CreateScopedBatch(
                CompositionBatchTypes.Animation
            );
            batch.Completed += OnAnimationBatchCompleted;
            _activeBatch = batch;
            _marqueePanelVisual.StartAnimation(animation);
            batch.End();
        }

        if (
            resume
            && previousProgress is > 0f and < 1f
            && _marqueePanelVisual.TryGetAnimationController(CompositionFactory.TRANSLATION)
                is { } controller
        )
        {
            controller.Progress = previousProgress;
        }

        _isPlaying = true;
        if (!wasPlaying)
        {
            MarqueeBegan?.Invoke(this, EventArgs.Empty);
        }

        return true;
    }

    private Vector3KeyFrameAnimation CreateMarqueeCompositionAnimation(
        Visual targetVisual,
        double start,
        double end,
        TimeSpan duration,
        bool isForever,
        int iterationCount
    )
    {
        CompositionEasingFunction linearEase = targetVisual.Compositor.GetLinearEase();
        Vector3KeyFrameAnimation animation = targetVisual
            .CreateVector3KeyFrameAnimation(CompositionFactory.TRANSLATION)
            .AddKeyFrame(0f, ToTranslationVector(start))
            .SetDuration(duration)
            .SetStopBehavior(AnimationStopBehavior.SetToInitialValue);

        if (IsBouncing)
        {
            animation
                .AddKeyFrame(0.5f, ToTranslationVector(end), linearEase)
                .AddKeyFrame(1f, ToTranslationVector(start), linearEase);
        }
        else
        {
            animation.AddKeyFrame(1f, ToTranslationVector(end), linearEase);
        }

        if (isForever)
        {
            animation.SetIterationBehavior(AnimationIterationBehavior.Forever);
        }
        else
        {
            animation.SetIterationBehavior(AnimationIterationBehavior.Count);
            animation.IterationCount = iterationCount;
        }

        return animation;
    }

    private Vector3 ToTranslationVector(double offset)
    {
        return IsDirectionHorizontal
            ? new Vector3((float)offset, 0f, 0f)
            : new Vector3(0f, (float)offset, 0f);
    }

    private int ResolveIterationCount(TimeSpan singleIterationDuration)
    {
        return RepeatBehavior.Type switch
        {
            RepeatBehaviorType.Count => (int)Math.Round(RepeatBehavior.Count),
            RepeatBehaviorType.Duration when singleIterationDuration > TimeSpan.Zero => (int)
                Math.Ceiling(RepeatBehavior.Duration / singleIterationDuration),
            _ => 1,
        };
    }

    private void StopAnimationInternal(bool fireStoppedEvent)
    {
        DetachBatch();

        if (_marqueePanelVisual is not null)
        {
            _marqueePanelVisual.StopAnimation(CompositionFactory.TRANSLATION);
            _marqueePanelVisual.SetTranslation(Vector3.Zero);
        }

        _segment2?.Opacity = 0d;

        bool wasPlaying = _isPlaying;
        _isPlaying = false;

        if (fireStoppedEvent && wasPlaying)
        {
            MarqueeStopped?.Invoke(this, EventArgs.Empty);
        }
    }

    private void DetachBatch()
    {
        if (_activeBatch is null)
        {
            return;
        }

        _activeBatch.Completed -= OnAnimationBatchCompleted;
        _activeBatch.Dispose();
        _activeBatch = null;
    }

    private void OnAnimationBatchCompleted(object sender, CompositionBatchCompletedEventArgs args)
    {
        if (!ReferenceEquals(sender, _activeBatch))
        {
            return;
        }

        _wantsToRun = false;
        StopAnimationInternal(fireStoppedEvent: true);
        MarqueeCompleted?.Invoke(this, EventArgs.Empty);
    }

    private static bool IsSizeClose(Size a, Size b)
    {
        return Math.Abs(a.Width - b.Width) < SizeTolerance
            && Math.Abs(a.Height - b.Height) < SizeTolerance;
    }

    private static string GetVisualStateName(MarqueeDirection direction)
    {
        return direction switch
        {
            MarqueeDirection.Left => LeftwardsVisualStateName,
            MarqueeDirection.Right => RightwardsVisualStateName,
            MarqueeDirection.Up => UpwardsVisualStateName,
            MarqueeDirection.Down => DownwardsVisualStateName,
            _ => LeftwardsVisualStateName,
        };
    }

    private static string GetVisualStateName(MarqueeBehavior behavior)
    {
        return behavior switch
        {
            MarqueeBehavior.Ticker => TickerVisualStateName,
            MarqueeBehavior.Looping => LoopingVisualStateName,
            MarqueeBehavior.Bouncing => BouncingVisualStateName,
            _ => TickerVisualStateName,
        };
    }

    private static void OnBehaviorPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not MarqueeText control)
        {
            return;
        }

        MarqueeBehavior newBehavior = (MarqueeBehavior)e.NewValue;
        VisualStateManager.GoToState(control, GetVisualStateName(newBehavior), false);

        control.StopAnimationInternal(fireStoppedEvent: false);
        if (control._wantsToRun && control.IsLoaded)
        {
            control.ScheduleAnimationUpdate(resume: false);
        }
    }

    private static void OnDirectionPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not MarqueeText control)
        {
            return;
        }

        MarqueeDirection oldDirection = (MarqueeDirection)e.OldValue;
        MarqueeDirection newDirection = (MarqueeDirection)e.NewValue;
        bool oldAxisX = oldDirection is MarqueeDirection.Left or MarqueeDirection.Right;
        bool newAxisX = newDirection is MarqueeDirection.Left or MarqueeDirection.Right;

        VisualStateManager.GoToState(control, GetVisualStateName(newDirection), false);

        if (oldAxisX != newAxisX)
        {
            control.StopAnimationInternal(fireStoppedEvent: false);
        }

        if (control._wantsToRun && control.IsLoaded)
        {
            control.ScheduleAnimationUpdate(resume: false);
        }
    }

    private static void OnAnimationPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is not MarqueeText control)
        {
            return;
        }

        if (control._wantsToRun && control.IsLoaded)
        {
            control.ScheduleAnimationUpdate(resume: false);
        }
    }
}
