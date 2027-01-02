using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Core.Enums;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Novel;

internal sealed partial class NovelReaderBody
{
    private const double SwipeStartDeadZone = 6d;
    private const double SwipeDistanceThresholdRatio = 0.16d;
    private const double SwipeDistanceMinThreshold = 56d;
    private const double SwipeDistanceMaxThreshold = 160d;
    private const double SwipeVelocityThreshold = 0.45d;
    private const double SwipeEdgeDampingFactor = 0.25d;
    private const long WheelCooldownMs = 140;
    private const int HorizontalWheelThreshold = 80;
    private const int HorizontalWheelIdleResetMs = 200;
    private const long HorizontalWheelMinCooldownMs = 220;
    private const int HorizontalWheelReArmMinDelta = 10;
    private const int HorizontalWheelReArmMinRise = 6;
    private const double HorizontalWheelReArmRiseFactor = 1.5d;

    private long _lastWheelTurnTickMs;
    private int _horizontalWheelAccumulatedDelta;
    private int _horizontalWheelLastDirection;
    private int _horizontalWheelLastAbsDelta;
    private bool _horizontalWheelGestureTurned;
    private long _horizontalWheelLastEventTickMs;
    private long _horizontalWheelLastTurnTickMs;
    private Point _pointerDownPos;
    private bool _isPointerDown;
    private bool _isTouchDragging;
    private bool _isTouchDragVisualActive;
    private bool _suppressNextClickTurn;
    private double _touchDragOffsetX;

    private void ResetInputState()
    {
        _lastWheelTurnTickMs = 0;
        _horizontalWheelAccumulatedDelta = 0;
        _horizontalWheelLastDirection = 0;
        _horizontalWheelLastAbsDelta = 0;
        _horizontalWheelGestureTurned = false;
        _horizontalWheelLastEventTickMs = 0;
        _horizontalWheelLastTurnTickMs = 0;
        ResetTouchDragState();
    }

    private bool IsWheelCooling(long now) =>
        _lastWheelTurnTickMs > 0 && now - _lastWheelTurnTickMs < WheelCooldownMs;

    private void ResetTouchDragState()
    {
        _isTouchDragging = false;
        _isTouchDragVisualActive = false;
        _suppressNextClickTurn = false;
        _touchDragOffsetX = 0d;
    }

    private void OnSurfacePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _suppressNextClickTurn = false;
        if (
            _isTouchDragging
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || !ViewModel.SettingsVm.ActiveSettings.ClickToTurnPage
        )
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(SurfaceRoot);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pointerDownPos = point.Position;
        _isPointerDown = true;
    }

    private void OnSurfacePointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_suppressNextClickTurn || _isTouchDragging)
        {
            _isPointerDown = false;
            _suppressNextClickTurn = false;
            return;
        }

        if (
            !_isPointerDown
            || ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || !ViewModel.SettingsVm.ActiveSettings.ClickToTurnPage
        )
        {
            _isPointerDown = false;
            return;
        }

        _isPointerDown = false;
        Point releasePos = e.GetCurrentPoint(SurfaceRoot).Position;
        if (
            Math.Abs(releasePos.X - _pointerDownPos.X) > 6
            || Math.Abs(releasePos.Y - _pointerDownPos.Y) > 6
            || HasActiveSelection()
            || (e.OriginalSource is DependencyObject src && IsInsideInteractiveControl(src))
        )
        {
            return;
        }

        double width = SurfaceRoot.ActualWidth;
        if (width <= 0)
        {
            return;
        }

        if (releasePos.X <= width * 0.2)
        {
            MoveSpread(-1);
        }
        else if (releasePos.X >= width * 0.8)
        {
            MoveSpread(1);
        }
    }

    private void OnSurfacePointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (
            ViewModel is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || !ViewModel.SettingsVm.ActiveSettings.WheelToTurnPage
            || e.KeyModifiers.HasFlag(global::Windows.System.VirtualKeyModifiers.Control)
        )
        {
            return;
        }

        PointerPointProperties props = e.GetCurrentPoint(SurfaceRoot).Properties;
        int delta = props.MouseWheelDelta;
        if (delta == 0)
        {
            e.Handled = true;
            return;
        }

        if (props.IsHorizontalMouseWheel)
        {
            HandleHorizontalWheel(delta);
            e.Handled = true;
            return;
        }

        long now = Environment.TickCount64;
        if (IsWheelCooling(now))
        {
            e.Handled = true;
            return;
        }

        _lastWheelTurnTickMs = now;
        MoveSpread(delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    private void HandleHorizontalWheel(int delta)
    {
        int direction = Math.Sign(delta);
        int absDelta = Math.Abs(delta);
        long now = Environment.TickCount64;
        bool isIdleReset =
            _horizontalWheelLastEventTickMs > 0
            && now - _horizontalWheelLastEventTickMs >= HorizontalWheelIdleResetMs;
        _horizontalWheelLastEventTickMs = now;

        if (isIdleReset)
        {
            _horizontalWheelAccumulatedDelta = 0;
            _horizontalWheelLastAbsDelta = 0;
            _horizontalWheelGestureTurned = false;
        }

        // 普通鼠标横向拨轮通常为 120 的整数倍且无惯性流，走短冷却；
        // 精密触控板双指横滑会连续发送小幅 delta 与惯性尾流，按位移累计并在手势静止前锁定，
        // 同时结合固定冷却 + 加速/反向识别避免连续快速滑动时被无限重置锁死
        if (delta % 120 == 0 && !_horizontalWheelGestureTurned)
        {
            if (IsWheelCooling(now))
            {
                return;
            }

            _lastWheelTurnTickMs = now;
            _horizontalWheelLastDirection = direction;
            _horizontalWheelLastAbsDelta = absDelta;
            _horizontalWheelLastTurnTickMs = now;
            MoveSpread(direction);
            return;
        }

        if (_horizontalWheelGestureTurned)
        {
            if (now - _horizontalWheelLastTurnTickMs < HorizontalWheelMinCooldownMs)
            {
                // 冷却期内只记录更低的衰减值，防止下一次快速重滑在冷却结束前被峰值覆盖
                _horizontalWheelLastAbsDelta = Math.Min(_horizontalWheelLastAbsDelta, absDelta);
                return;
            }

            bool isDirectionReversed = direction != _horizontalWheelLastDirection;
            bool isNewAcceleration =
                absDelta >= HorizontalWheelReArmMinDelta
                && absDelta - _horizontalWheelLastAbsDelta >= HorizontalWheelReArmMinRise
                && absDelta >= _horizontalWheelLastAbsDelta * HorizontalWheelReArmRiseFactor;

            if (!isDirectionReversed && !isNewAcceleration)
            {
                _horizontalWheelLastAbsDelta = absDelta;
                return;
            }

            _horizontalWheelGestureTurned = false;
            _horizontalWheelAccumulatedDelta = 0;
        }

        _horizontalWheelLastAbsDelta = absDelta;

        if (IsWheelCooling(now))
        {
            // 若快滑首帧恰好落在 120 整数倍，后续连续帧到达时锁定本次手势避免连翻
            _horizontalWheelGestureTurned = true;
            _horizontalWheelAccumulatedDelta = 0;
            return;
        }

        if (
            _horizontalWheelAccumulatedDelta != 0
            && direction != Math.Sign(_horizontalWheelAccumulatedDelta)
        )
        {
            _horizontalWheelAccumulatedDelta = 0;
        }

        _horizontalWheelAccumulatedDelta += delta;
        if (Math.Abs(_horizontalWheelAccumulatedDelta) >= HorizontalWheelThreshold)
        {
            _horizontalWheelGestureTurned = true;
            _horizontalWheelLastDirection = direction;
            _horizontalWheelLastTurnTickMs = now;
            _horizontalWheelAccumulatedDelta = 0;
            MoveSpread(direction);
        }
    }

    private void OnPagedManipulationStarted(object sender, ManipulationStartedRoutedEventArgs e)
    {
        if (
            e.PointerDeviceType != PointerDeviceType.Touch
            || ViewModel is null
            || _currentDoc is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || SurfaceRoot.ActualWidth <= 0
            || HasActiveSelection()
            || (e.OriginalSource is DependencyObject src && IsInsideInteractiveControl(src))
        )
        {
            return;
        }

        _isTouchDragging = true;
        _isTouchDragVisualActive = false;
        _touchDragOffsetX = 0d;
    }

    private void OnPagedManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e)
    {
        if (!_isTouchDragging)
        {
            return;
        }

        double viewportWidth = SurfaceRoot.ActualWidth;
        if (
            e.PointerDeviceType != PointerDeviceType.Touch
            || ViewModel is null
            || _currentDoc is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || viewportWidth <= 0
            || HasActiveSelection()
        )
        {
            CancelActiveTouchDrag(viewportWidth);
            return;
        }

        double rawDeltaX = e.Cumulative.Translation.X;
        if (!_isTouchDragVisualActive && Math.Abs(rawDeltaX) < SwipeStartDeadZone)
        {
            return;
        }

        _isPointerDown = false;
        _suppressNextClickTurn = true;

        if (ViewModel.SettingsVm.ActiveSettings.PageTransition == NovelPageTransition.Slide)
        {
            if (!_isTouchDragVisualActive)
            {
                _isTouchDragVisualActive = true;
                BeginPagedDrag();
            }

            bool isDraggingPastStart = _currentSpreadIndex == 0 && rawDeltaX > 0;
            bool isDraggingPastEnd = _currentSpreadIndex >= _totalSpreads - 1 && rawDeltaX < 0;
            double visualOffset =
                isDraggingPastStart || isDraggingPastEnd
                    ? Math.Clamp(
                        rawDeltaX * SwipeEdgeDampingFactor,
                        -viewportWidth * SwipeEdgeDampingFactor,
                        viewportWidth * SwipeEdgeDampingFactor
                    )
                    : Math.Clamp(rawDeltaX, -viewportWidth, viewportWidth);

            _touchDragOffsetX = visualOffset;
            UpdatePagedDragOffset(viewportWidth, visualOffset);
        }
        else
        {
            _isTouchDragVisualActive = true;
        }

        e.Handled = true;
    }

    private void OnPagedManipulationCompleted(object sender, ManipulationCompletedRoutedEventArgs e)
    {
        if (!_isTouchDragging)
        {
            return;
        }

        double viewportWidth = SurfaceRoot.ActualWidth;
        double draggedOffsetX = _touchDragOffsetX;
        bool hadSlideDrag =
            _isTouchDragVisualActive
            && ViewModel?.SettingsVm.ActiveSettings.PageTransition == NovelPageTransition.Slide;
        bool hadAnyDrag = _isTouchDragVisualActive;

        _isTouchDragging = false;
        _isTouchDragVisualActive = false;
        _touchDragOffsetX = 0d;
        _isPointerDown = false;

        if (
            ViewModel is null
            || _currentDoc is null
            || ViewModel.SettingsVm.ActiveSettings.Mode != NovelReaderMode.Paged
            || viewportWidth <= 0
        )
        {
            if (hadSlideDrag && viewportWidth > 0)
            {
                SnapPagedDragBack(viewportWidth, draggedOffsetX);
            }

            return;
        }

        double rawDeltaX = e.Cumulative.Translation.X;
        double velocityX = e.Velocities.Linear.X;
        double threshold = Math.Clamp(
            viewportWidth * SwipeDistanceThresholdRatio,
            SwipeDistanceMinThreshold,
            SwipeDistanceMaxThreshold
        );

        int pageDelta = 0;
        if (Math.Abs(velocityX) >= SwipeVelocityThreshold)
        {
            pageDelta = velocityX < 0 ? 1 : -1;
        }
        else if (rawDeltaX <= -threshold)
        {
            pageDelta = 1;
        }
        else if (rawDeltaX >= threshold)
        {
            pageDelta = -1;
        }

        if (hadAnyDrag || pageDelta != 0)
        {
            _suppressNextClickTurn = true;
            e.Handled = true;
        }

        if (pageDelta == 0)
        {
            if (hadSlideDrag)
            {
                SnapPagedDragBack(viewportWidth, draggedOffsetX);
            }

            return;
        }

        MoveSpreadFromDrag(pageDelta, draggedOffsetX, hadSlideDrag);
    }

    private void CancelActiveTouchDrag(double viewportWidth)
    {
        double draggedOffsetX = _touchDragOffsetX;
        bool hadSlideDrag =
            _isTouchDragVisualActive
            && ViewModel?.SettingsVm.ActiveSettings.PageTransition == NovelPageTransition.Slide;

        _isTouchDragging = false;
        _isTouchDragVisualActive = false;
        _touchDragOffsetX = 0d;
        _isPointerDown = false;

        if (hadSlideDrag && viewportWidth > 0)
        {
            SnapPagedDragBack(viewportWidth, draggedOffsetX);
        }
    }

    private bool HasActiveSelection()
    {
        foreach (FrameworkElement col in _pagedColumns)
        {
            if (col is RichTextBlock rtb && !string.IsNullOrEmpty(rtb.SelectedText))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInsideInteractiveControl(DependencyObject source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is Button or ToggleSwitch or Slider or ComboBox or TextBox)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }
}
