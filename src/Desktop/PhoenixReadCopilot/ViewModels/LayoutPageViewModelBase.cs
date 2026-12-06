using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;

namespace PhoenixReadCopilot.ViewModels;

/// <summary>
/// 布局页面视图模型基类.
/// </summary>
internal abstract partial class LayoutPageViewModelBase : ViewModelBase
{
    private double _lastAvailableWidth;
    private bool _isAutoHideSuppressedInNarrowWindow;

    /// <summary>
    /// 应用设置.
    /// </summary>
    protected readonly AppSettings _settings;

    [ObservableProperty]
    public partial double NavColumnWidth { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavColumnHidden))]
    public partial bool IsNavColumnManualHide { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNavColumnHidden))]
    public partial bool IsNavColumnAutoHidden { get; set; }

    /// <summary>
    /// 侧栏当前实际是否处于隐藏状态（手动隐藏或窄窗临时隐藏）.
    /// </summary>
    public bool IsNavColumnHidden
    {
        get => IsNavColumnManualHide || IsNavColumnAutoHidden;
        set
        {
            if (IsNavColumnHidden == value)
            {
                return;
            }

            if (value)
            {
                IsNavColumnManualHide = true;
            }
            else if (IsNavColumnAutoHidden && !IsNavColumnManualHide)
            {
                _isAutoHideSuppressedInNarrowWindow = true;
                IsNavColumnAutoHidden = false;
            }
            else
            {
                IsNavColumnManualHide = false;
                if (_lastAvailableWidth > 0 && _lastAvailableWidth < GetAutoHideWidthThreshold())
                {
                    _isAutoHideSuppressedInNarrowWindow = true;
                    IsNavColumnAutoHidden = false;
                }
            }
        }
    }

    protected LayoutPageViewModelBase(ISettingsService settingsService)
    {
        _settings = settingsService.Settings;
        NavColumnWidth = _settings.GetNavColumnWidth(GetPageKey(), GetDefaultNavColumnWidth());
        IsNavColumnManualHide = _settings.GetNavColumnManualHide(GetPageKey(), false);
    }

    /// <summary>
    /// 获取页面名称.
    /// </summary>
    /// <returns>页面名称.</returns>
    protected abstract string GetPageKey();

    /// <summary>
    /// 获取默认导航栏宽度.
    /// </summary>
    /// <returns>宽度.</returns>
    protected virtual double GetDefaultNavColumnWidth() => 240d;

    /// <summary>
    /// 是否启用窄窗自动临时隐藏侧栏.
    /// </summary>
    protected virtual bool EnableAutoHideNavColumn() => true;

    /// <summary>
    /// 触发窄窗临时隐藏侧栏的页面可用宽度阈值.
    /// </summary>
    protected virtual double GetAutoHideWidthThreshold() => 760d;

    /// <summary>
    /// 宽窗自动恢复显示侧栏的页面可用宽度阈值.
    /// </summary>
    protected virtual double GetAutoShowWidthThreshold() => 840d;

    /// <summary>
    /// 更新页面可用宽度，按滞回阈值自动临时隐藏或恢复侧栏.
    /// </summary>
    public void UpdateAvailableWidth(double availableWidth)
    {
        if (availableWidth <= 0 || double.IsNaN(availableWidth))
        {
            return;
        }

        _lastAvailableWidth = availableWidth;
        EvaluateAutoHide();
    }

    /// <summary>
    /// 根据最近一次记录的页面宽度重新评估窄窗临时隐藏状态.
    /// </summary>
    protected void EvaluateAutoHide()
    {
        if (!EnableAutoHideNavColumn() || _lastAvailableWidth <= 0)
        {
            if (IsNavColumnAutoHidden)
            {
                IsNavColumnAutoHidden = false;
            }

            return;
        }

        double hideThreshold = GetAutoHideWidthThreshold();
        double showThreshold = Math.Max(hideThreshold + 40d, GetAutoShowWidthThreshold());

        if (_lastAvailableWidth >= showThreshold)
        {
            _isAutoHideSuppressedInNarrowWindow = false;
            if (IsNavColumnAutoHidden)
            {
                IsNavColumnAutoHidden = false;
            }
        }
        else if (_lastAvailableWidth < hideThreshold)
        {
            if (
                !IsNavColumnManualHide
                && !IsNavColumnAutoHidden
                && !_isAutoHideSuppressedInNarrowWindow
            )
            {
                IsNavColumnAutoHidden = true;
            }
        }
    }

    /// <summary>
    /// 根据当前隐藏状态与设置刷新侧栏宽度.
    /// </summary>
    protected void RefreshNavColumnWidth() =>
        NavColumnWidth = IsNavColumnHidden
            ? 0
            : _settings.GetNavColumnWidth(GetPageKey(), GetDefaultNavColumnWidth());

    /// <summary>
    /// 导航栏手动关闭时的行为.
    /// </summary>
    protected virtual void IsNavManualHideChanged(bool value) => RefreshNavColumnWidth();

    partial void OnNavColumnWidthChanged(double value)
    {
        if (value > 0 && !IsNavColumnHidden)
        {
            _settings.SetNavColumnWidth(GetPageKey(), value);
        }
    }

    partial void OnIsNavColumnManualHideChanged(bool value)
    {
        _settings.SetNavColumnManualHide(GetPageKey(), value);
        IsNavManualHideChanged(value);
    }

    partial void OnIsNavColumnAutoHiddenChanged(bool value) => RefreshNavColumnWidth();
}
