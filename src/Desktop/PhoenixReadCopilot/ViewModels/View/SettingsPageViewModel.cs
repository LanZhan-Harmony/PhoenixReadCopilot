using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.Storage.Pickers;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Services;
using PhoenixReadCopilot.Strings;
using Windows.Storage;
using Windows.System;
using Windows.UI;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 设置页面视图模型.
/// </summary>
internal sealed partial class SettingsPageViewModel : ViewModelBase
{
    private readonly IWindowService _windowService;
    private readonly INavigationService _navigationService;
    private readonly IPathService _pathService;
    private readonly INotificationService _notificationService;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly IMaterialSelectorService _materialSelectorService;
    private readonly IDialogService _dialogService;
    private readonly AppUpdateService _appUpdateService;
    private readonly IBossKeyService _bossKeyService;
    private readonly IImageCacheService _imageCacheService;
    public AppSettings Settings;

    [ObservableProperty]
    public partial List<object> BossKeyVisuals { get; set; } = [];

    /// <summary>
    /// 可选应用主题列表.
    /// </summary>
    public List<AppTheme> AppThemeCollection { get; } = [.. Enum.GetValues<AppTheme>()];

    /// <summary>
    /// 是否显示顶部导航栏.
    /// </summary>
    public bool IsTopNavShown => Settings.IsTopNavBarShown;

    /// <summary>
    /// 可选窗口材质列表.
    /// </summary>
    public List<BackdropMaterialType> BackdropMaterialCollection { get; } =
    [.. Enum.GetValues<BackdropMaterialType>()];

    /// <summary>
    /// 当前选中的窗口材质.
    /// </summary>
    public BackdropMaterialType SelectedBackdropMaterial
    {
        get => Settings.BackdropMaterial;
        set
        {
            if (Settings.BackdropMaterial != value)
            {
                _materialSelectorService.SetMaterial(value);
            }
        }
    }

    /// <summary>
    /// 窗口失焦后是否停止背景更新.
    /// </summary>
    public bool IsBackdropFallbackEnabled
    {
        get => Settings.IsBackdropFallbackEnabled;
        set
        {
            if (Settings.IsBackdropFallbackEnabled != value)
            {
                _materialSelectorService.SetFallbackEnabled(value);
            }
        }
    }

    /// <summary>
    /// 窗口背景不透明度 (0-100).
    /// </summary>
    public double BackdropLuminosityOpacity
    {
        get => Settings.BackdropLuminosityOpacity;
        set
        {
            byte clamped = (byte)Math.Clamp(Math.Round(value), 0, 100);
            if (Settings.BackdropLuminosityOpacity != clamped)
            {
                _materialSelectorService.SetLuminosityOpacity(clamped);
            }
        }
    }

    /// <summary>
    /// 窗口背景着色颜色.
    /// </summary>
    public Color BackdropTintColor
    {
        get => _materialSelectorService.TintColor;
        set
        {
            if (_materialSelectorService.TintColor != value)
            {
                _materialSelectorService.SetTintColor(value);
            }
        }
    }

    /// <summary>
    /// 当前材质是否支持失焦回退配置.
    /// </summary>
    public bool SupportsBackdropFallback => _materialSelectorService.SupportsFallback;

    /// <summary>
    /// 当前材质是否支持不透明度调节.
    /// </summary>
    public bool SupportsBackdropLuminosityOpacity =>
        _materialSelectorService.SupportsLuminosityOpacity;

    /// <summary>
    /// 当前材质是否支持自定义背景颜色.
    /// </summary>
    public bool SupportsBackdropTintColor => _materialSelectorService.SupportsTintColor;

    public string PackageVersion { get; set; } = RuntimeHelper.AppVersion;

    /// <summary>
    /// 是否显示手动检查更新按钮 (仅在非 MSIX 环境下显示).
    /// </summary>
    public bool IsCheckUpdateVisible => !RuntimeHelper.IsMSIX;

    /// <summary>
    /// 是否显示开始菜单快捷方式设置卡片 (仅在非 MSIX 环境下显示).
    /// </summary>
    public bool IsStartMenuShortcutVisible => !RuntimeHelper.IsMSIX;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartMenuShortcutButtonText))]
    public partial bool HasStartMenuShortcut { get; set; }

    public string StartMenuShortcutButtonText =>
        HasStartMenuShortcut ? Resources.Delete : Resources.CreateShortcut;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckUpdateButtonText))]
    public partial bool IsCheckingUpdate { get; set; }

    public string CheckUpdateButtonText =>
        IsCheckingUpdate ? Resources.CheckingUpdate : Resources.CheckUpdate;

    [ObservableProperty]
    public partial List<PlayerDisplayMode> PlayerDisplayModeCollection { get; set; }

    [ObservableProperty]
    public partial List<VideoQualityPreference> PreferQualityCollection { get; set; }

    [ObservableProperty]
    public partial List<PlayerType> PlayerTypeCollection { get; set; }

    [ObservableProperty]
    public partial List<MTCBehavior> MTCBehaviorCollection { get; set; }

    public List<MpvDecodeMode> MpvDecodeModeCollection { get; } =
    [.. Enum.GetValues<MpvDecodeMode>()];

    public List<MpvVideoOutputMode> MpvVideoOutputCollection { get; } =
    [.. Enum.GetValues<MpvVideoOutputMode>()];

    public List<MpvProfileMode> MpvProfileCollection { get; } =
    [.. Enum.GetValues<MpvProfileMode>()];

    public List<MpvHrSeekMode> MpvHrSeekCollection { get; } = [.. Enum.GetValues<MpvHrSeekMode>()];

    public List<MpvLogVerbosity> MpvLogVerbosityCollection { get; } =
    [.. Enum.GetValues<MpvLogVerbosity>()];

    public bool IsMpvPlayerSelected => Settings.PlayerType == PlayerType.Mpv;

    public bool IsMpvCustomConfigSelected => Settings.MpvDecodeMode == MpvDecodeMode.Custom;

    public bool IsMpvBuiltInOptionsEnabled => IsMpvPlayerSelected && !IsMpvCustomConfigSelected;

    public double MpvMaxCacheMiB
    {
        get => Settings.MpvMaxCacheMiB;
        set
        {
            if (!double.IsNaN(value))
            {
                int clamped = Math.Clamp((int)Math.Round(value), 1, 2048);
                if (Settings.MpvMaxCacheMiB != clamped)
                {
                    Settings.MpvMaxCacheMiB = clamped;
                }
            }
        }
    }

    public double MpvMaxBackCacheMiB
    {
        get => Settings.MpvMaxBackCacheMiB;
        set
        {
            if (!double.IsNaN(value))
            {
                int clamped = Math.Clamp((int)Math.Round(value), 0, 1024);
                if (Settings.MpvMaxBackCacheMiB != clamped)
                {
                    Settings.MpvMaxBackCacheMiB = clamped;
                }
            }
        }
    }

    public double MpvMaxCacheSeconds
    {
        get => Settings.MpvMaxCacheSeconds;
        set
        {
            if (!double.IsNaN(value))
            {
                int clamped = Math.Clamp((int)Math.Round(value), 1, 1200);
                if (Settings.MpvMaxCacheSeconds != clamped)
                {
                    Settings.MpvMaxCacheSeconds = clamped;
                }
            }
        }
    }

    public SettingsPageViewModel(
        ISettingsService settingsService,
        IWindowService windowService,
        INavigationService navigationService,
        IPathService pathService,
        INotificationService notificationService,
        IThemeSelectorService themeSelectorService,
        IMaterialSelectorService materialSelectorService,
        IDialogService dialogService,
        AppUpdateService appUpdateService,
        IBossKeyService bossKeyService,
        IImageCacheService imageCacheService
    )
    {
        Settings = settingsService.Settings;
        _bossKeyService = bossKeyService;
        _imageCacheService = imageCacheService;
        BossKeyVisuals = _bossKeyService.ParseShortcutKeys(Settings.BossKey);
        PlayerDisplayModeCollection = [.. Enum.GetValues<PlayerDisplayMode>()];
        PreferQualityCollection =
        [
            .. Enum.GetValues<VideoQualityPreference>().OrderByDescending(q => (int)q),
        ];
        PlayerTypeCollection = [.. Enum.GetValues<PlayerType>()];
        MTCBehaviorCollection = [.. Enum.GetValues<MTCBehavior>()];

        _windowService = windowService;
        _navigationService = navigationService;
        _pathService = pathService;
        _notificationService = notificationService;
        _themeSelectorService = themeSelectorService;
        _materialSelectorService = materialSelectorService;
        _dialogService = dialogService;
        _appUpdateService = appUpdateService;
        HasStartMenuShortcut = !RuntimeHelper.IsMSIX && AppIdentityHelper.HasStartMenuShortcut();
        _materialSelectorService.AppearanceChanged += OnMaterialAppearanceChanged;
        Settings.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName is null)
            {
                return;
            }

            OnPropertyChanged(e.PropertyName);
            switch (e.PropertyName)
            {
                case nameof(AppSettings.AppTheme):
                    _themeSelectorService.SetTheme(Settings.AppTheme);
                    break;
                case nameof(AppSettings.IsTopNavBarShown):
                    OnPropertyChanged(nameof(IsTopNavShown));
                    _navigationService.IsTopNavBarShown = Settings.IsTopNavBarShown;
                    break;
                case nameof(AppSettings.PlayerType):
                    OnPropertyChanged(nameof(IsMpvPlayerSelected));
                    OnPropertyChanged(nameof(IsMpvBuiltInOptionsEnabled));
                    break;
                case nameof(AppSettings.MpvDecodeMode):
                    OnPropertyChanged(nameof(IsMpvCustomConfigSelected));
                    OnPropertyChanged(nameof(IsMpvBuiltInOptionsEnabled));
                    break;
                case nameof(AppSettings.MpvMaxCacheMiB):
                    OnPropertyChanged(nameof(MpvMaxCacheMiB));
                    break;
                case nameof(AppSettings.MpvMaxBackCacheMiB):
                    OnPropertyChanged(nameof(MpvMaxBackCacheMiB));
                    break;
                case nameof(AppSettings.MpvMaxCacheSeconds):
                    OnPropertyChanged(nameof(MpvMaxCacheSeconds));
                    break;
                case nameof(AppSettings.BossKey):
                    BossKeyVisuals = _bossKeyService.ParseShortcutKeys(Settings.BossKey);
                    break;
            }
        };
    }

    private void OnMaterialAppearanceChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(SelectedBackdropMaterial));
        OnPropertyChanged(nameof(IsBackdropFallbackEnabled));
        OnPropertyChanged(nameof(BackdropLuminosityOpacity));
        OnPropertyChanged(nameof(BackdropTintColor));
        OnPropertyChanged(nameof(SupportsBackdropFallback));
        OnPropertyChanged(nameof(SupportsBackdropLuminosityOpacity));
        OnPropertyChanged(nameof(SupportsBackdropTintColor));
    }

    [RelayCommand]
    private void ResetMaterial()
    {
        _materialSelectorService.ResetMaterial();
    }

    [RelayCommand]
    private async Task ChooseDownloadFolderAsync()
    {
        try
        {
            FolderPicker picker = new(_windowService.GetActiveWindowId() ?? default)
            {
                SuggestedStartLocation = PickerLocationId.Desktop,
            };

            PickFolderResult? result = await picker.PickSingleFolderAsync();
            string? folderPath = result?.Path;
            if (folderPath is not null)
            {
                Settings.DownloadFolder = folderPath;
            }
        }
        catch { }
    }

    [RelayCommand]
    private async Task OpenDownloadFolderAsync()
    {
        Directory.CreateDirectory(Settings.DownloadFolder);
        await Launcher.LaunchFolderPathAsync(Settings.DownloadFolder);
    }

    [RelayCommand]
    private async Task ChooseScreenshotFolderAsync()
    {
        try
        {
            FolderPicker picker = new(_windowService.GetActiveWindowId() ?? default)
            {
                SuggestedStartLocation = PickerLocationId.PicturesLibrary,
            };

            PickFolderResult? result = await picker.PickSingleFolderAsync();
            string? folderPath = result?.Path;
            if (folderPath is not null)
            {
                Settings.ScreenShotFolder = folderPath;
            }
        }
        catch { }
    }

    [RelayCommand]
    private async Task OpenScreenshotFolderAsync()
    {
        Directory.CreateDirectory(Settings.ScreenShotFolder);
        await Launcher.LaunchFolderPathAsync(Settings.ScreenShotFolder);
    }

    [RelayCommand]
    private async Task OpenLoggerFolderAsync()
    {
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(
            _pathService.LogFolderPath
        );
        _ = await Launcher.LaunchFolderAsync(folder);
    }

    [RelayCommand]
    private void CleanLogger()
    {
        if (Directory.Exists(_pathService.LogFolderPath))
        {
            foreach (string file in Directory.GetFiles(_pathService.LogFolderPath))
            {
                try
                {
                    File.Delete(file);
                }
                catch { }
            }
        }

        _notificationService.ShowInAppNotification(Resources.LogEmptied, NotificationType.Success);
    }

    [RelayCommand]
    private async Task ResetApplicationAsync()
    {
        await _dialogService.ShowResetApplicationDialog();
    }

    [RelayCommand]
    private async Task ClearAuthenticationCredentialAsync()
    {
        await _dialogService.ShowClearAuthenticationCredentialDialog();
    }

    [RelayCommand]
    private async Task ClearCacheAsync()
    {
        try
        {
            Directory.Delete(_pathService.CacheFolderPath, true);
        }
        catch { }
        _imageCacheService.ClearMemoryIndex();
        _notificationService.ShowInAppNotification(
            Resources.CacheEmptied,
            NotificationType.Success
        );
    }

    [RelayCommand]
    private void ToggleStartMenuShortcut()
    {
        if (RuntimeHelper.IsMSIX)
        {
            return;
        }

        if (AppIdentityHelper.HasStartMenuShortcut())
        {
            AppIdentityHelper.DeleteStartMenuShortcut();
            HasStartMenuShortcut = AppIdentityHelper.HasStartMenuShortcut();
            _notificationService.ShowInAppNotification(
                Resources.StartMenuShortcutDeletedSucceed,
                NotificationType.Success
            );
        }
        else
        {
            AppIdentityHelper.EnsureStartMenuShortcut();
            HasStartMenuShortcut = AppIdentityHelper.HasStartMenuShortcut();
            if (HasStartMenuShortcut)
            {
                _notificationService.ShowInAppNotification(
                    Resources.StartMenuShortcutCreatedSucceed,
                    NotificationType.Success
                );
            }
        }
    }

    [RelayCommand]
    private async Task OpenMpvConfigAsync()
    {
        string configPath = MpvConfigHelper.EnsureConfigFile(_pathService.SettingsFolderPath);
        StorageFile file = await StorageFile.GetFileFromPathAsync(configPath);
        _ = await Launcher.LaunchFileAsync(file);
    }

    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        if (IsCheckingUpdate || RuntimeHelper.IsMSIX)
        {
            return;
        }

        IsCheckingUpdate = true;
        try
        {
            await _appUpdateService.CheckForUpdateManualAsync();
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }
}
