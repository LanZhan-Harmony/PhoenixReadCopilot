using Microsoft.UI.Dispatching;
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
    private DispatcherQueueTimer? _wheelCooldownTimer;
    private bool _isWheelCooling;
    private Point _pointerDownPos;
    private bool _isPointerDown;

    private void InitializeInputTimers()
    {
        _wheelCooldownTimer = DispatcherQueue.CreateTimer();
        _wheelCooldownTimer.Interval = TimeSpan.FromMilliseconds(140);
        _wheelCooldownTimer.IsRepeating = false;
        _wheelCooldownTimer.Tick += (_, _) => _isWheelCooling = false;
    }

    private void StopInputTimers() => _wheelCooldownTimer?.Stop();

    private void OnSurfacePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (
            ViewModel is null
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

        int delta = e.GetCurrentPoint(SurfaceRoot).Properties.MouseWheelDelta;
        if (delta == 0 || _isWheelCooling)
        {
            e.Handled = true;
            return;
        }

        _isWheelCooling = true;
        _wheelCooldownTimer?.Start();
        MoveSpread(delta > 0 ? -1 : 1);
        e.Handled = true;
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
