using CommunityToolkit.Mvvm.ComponentModel;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;

namespace PhoenixReadCopilot.ViewModels;

/// <summary>
/// 布局页面视图模型基类.
/// </summary>
internal abstract partial class LayoutPageViewModelBase : ViewModelBase
{
    /// <summary>
    /// 应用设置.
    /// </summary>
    protected readonly AppSettings _settings;

    [ObservableProperty]
    public partial double NavColumnWidth { get; set; }

    [ObservableProperty]
    public partial bool IsNavColumnManualHide { get; set; }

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
    /// 当前页面状态是否允许持久化导航栏宽度与显隐状态.
    /// </summary>
    protected virtual bool CanPersistNavColumnState() => true;

    /// <summary>
    /// 导航栏手动关闭时的行为.
    /// </summary>
    protected virtual void IsNavManualHideChanged(bool value) =>
        NavColumnWidth = value
            ? 0
            : CanPersistNavColumnState()
                ? _settings.GetNavColumnWidth(GetPageKey(), GetDefaultNavColumnWidth())
                : GetDefaultNavColumnWidth();

    partial void OnNavColumnWidthChanged(double value)
    {
        if (value > 0 && CanPersistNavColumnState())
        {
            _settings.SetNavColumnWidth(GetPageKey(), value);
        }
    }

    partial void OnIsNavColumnManualHideChanged(bool value)
    {
        if (CanPersistNavColumnState())
        {
            _settings.SetNavColumnManualHide(GetPageKey(), value);
        }

        IsNavManualHideChanged(value);
    }
}
