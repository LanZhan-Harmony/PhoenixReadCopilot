using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using Windows.UI;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 漫画画布预设背景色选项.
/// </summary>
internal sealed class ComicCanvasThemeOption(
    ComicCanvasTheme preset,
    Color backgroundColor,
    Color iconColor
)
{
    public ComicCanvasTheme Preset { get; } = preset;
    public Color BackgroundColor { get; } = backgroundColor;
    public Color IconColor { get; } = iconColor;
    public string Name => Converters.Converter.ComicCanvasThemeToText(Preset);
}

/// <summary>
/// 漫画阅读设置视图模型（支持全局默认与单书覆盖）.
/// </summary>
internal sealed partial class ComicSettingsViewModel : ViewModelBase, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IComicStoreService _comicStoreService;
    private readonly Debouncer _saveBookDebouncer;

    private string _comicId = string.Empty;
    private ComicReaderSettings? _bookSettings;
    private bool _isSwitchingSource;

    public static List<ComicWidthMode> WidthModes { get; } =
    [ComicWidthMode.FitWidth, ComicWidthMode.CustomPercent, ComicWidthMode.MaxPixelWidth];

    public static List<ComicCanvasThemeOption> CanvasThemePresets { get; } =
    [
        new(
            ComicCanvasTheme.System,
            Color.FromArgb(0, 0, 0, 0),
            Color.FromArgb(255, 128, 128, 128)
        ),
        new(
            ComicCanvasTheme.Light,
            Color.FromArgb(255, 250, 250, 250),
            Color.FromArgb(255, 42, 42, 42)
        ),
        new(
            ComicCanvasTheme.Dark,
            Color.FromArgb(255, 24, 24, 26),
            Color.FromArgb(255, 224, 224, 224)
        ),
        new(
            ComicCanvasTheme.Black,
            Color.FromArgb(255, 0, 0, 0),
            Color.FromArgb(255, 224, 224, 224)
        ),
    ];

    [ObservableProperty]
    public partial bool UseGlobalSettings { get; set; } = true;

    [ObservableProperty]
    public partial ComicReaderSettings ActiveSettings { get; set; }

    [ObservableProperty]
    public partial Color CustomCanvasBackgroundColor { get; set; }

    public event EventHandler? LayoutChanged;
    public event EventHandler? ThemeChanged;
    public event EventHandler? BehaviorChanged;
    public event EventHandler? CatalogThumbnailChanged;

    public ComicSettingsViewModel(
        ISettingsService settingsService,
        IComicStoreService comicStoreService
    )
    {
        _settingsService = settingsService;
        _comicStoreService = comicStoreService;
        _saveBookDebouncer = new Debouncer(TimeSpan.FromMilliseconds(400));

        ActiveSettings = _settingsService.Settings.GlobalComicReaderSettings;
        SyncHelperPropertiesFromActive();
        Subscribe(ActiveSettings);
    }

    public async Task LoadForComicAsync(
        string comicId,
        CancellationToken cancellationToken = default
    )
    {
        _comicId = comicId;
        _bookSettings = await _comicStoreService.GetBookSettingsAsync(comicId, cancellationToken);

        _isSwitchingSource = true;
        try
        {
            if (_bookSettings is { UseGlobalSettings: false })
            {
                UseGlobalSettings = false;
                SwitchActiveSettings(_bookSettings);
            }
            else
            {
                UseGlobalSettings = true;
                SwitchActiveSettings(_settingsService.Settings.GlobalComicReaderSettings);
            }
        }
        finally
        {
            _isSwitchingSource = false;
        }

        LayoutChanged?.Invoke(this, EventArgs.Empty);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
        CatalogThumbnailChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnUseGlobalSettingsChanged(bool value)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        if (value)
        {
            if (_bookSettings is not null)
            {
                _bookSettings.UseGlobalSettings = true;
                _ = SaveBookSettingsAsync();
            }

            SwitchActiveSettings(_settingsService.Settings.GlobalComicReaderSettings);
        }
        else
        {
            _bookSettings = _settingsService.Settings.GlobalComicReaderSettings.Clone();
            _bookSettings.UseGlobalSettings = false;
            SwitchActiveSettings(_bookSettings);
            _ = SaveBookSettingsAsync();
        }

        LayoutChanged?.Invoke(this, EventArgs.Empty);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
        BehaviorChanged?.Invoke(this, EventArgs.Empty);
        CatalogThumbnailChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnCustomCanvasBackgroundColorChanged(Color value)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        uint argb = ToArgb(value);
        if (ActiveSettings.CustomCanvasBackgroundColor != argb)
        {
            ActiveSettings.CanvasTheme = ComicCanvasTheme.Custom;
            ActiveSettings.UseCustomCanvasTheme = argb != 0;
            ActiveSettings.CustomCanvasBackgroundColor = argb;
        }
    }

    [RelayCommand]
    private void SelectCanvasThemePreset(ComicCanvasTheme preset)
    {
        if (preset == ComicCanvasTheme.System)
        {
            _isSwitchingSource = true;
            try
            {
                ActiveSettings.UseCustomCanvasTheme = false;
                ActiveSettings.CanvasTheme = ComicCanvasTheme.System;
                ActiveSettings.CustomCanvasBackgroundColor = 0x00000000;
                CustomCanvasBackgroundColor = Color.FromArgb(0, 0, 0, 0);
            }
            finally
            {
                _isSwitchingSource = false;
            }

            PersistActiveSettings();
            ThemeChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        ComicCanvasThemeOption? option = CanvasThemePresets.FirstOrDefault(p => p.Preset == preset);
        if (option is null)
        {
            return;
        }

        _isSwitchingSource = true;
        try
        {
            ActiveSettings.CanvasTheme = preset;
            ActiveSettings.UseCustomCanvasTheme = true;
            ActiveSettings.CustomCanvasBackgroundColor = ToArgb(option.BackgroundColor);
            CustomCanvasBackgroundColor = option.BackgroundColor;
        }
        finally
        {
            _isSwitchingSource = false;
        }

        PersistActiveSettings();
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ResetToDefaults()
    {
        ComicReaderSettings defaults = new();
        _isSwitchingSource = true;
        try
        {
            ActiveSettings.WidthMode = defaults.WidthMode;
            ActiveSettings.WidthPercent = defaults.WidthPercent;
            ActiveSettings.MaxPixelWidth = defaults.MaxPixelWidth;
            ActiveSettings.UseCustomCanvasTheme = defaults.UseCustomCanvasTheme;
            ActiveSettings.CanvasTheme = defaults.CanvasTheme;
            ActiveSettings.CustomCanvasBackgroundColor = defaults.CustomCanvasBackgroundColor;
            ActiveSettings.NightDimOpacity = defaults.NightDimOpacity;
            ActiveSettings.WheelScrollSpeed = defaults.WheelScrollSpeed;
            ActiveSettings.ClickToScroll = defaults.ClickToScroll;
            ActiveSettings.ShowBottomChapterTitle = defaults.ShowBottomChapterTitle;
            ActiveSettings.ShowCatalogThumbnails = defaults.ShowCatalogThumbnails;
            SyncHelperPropertiesFromActive();
        }
        finally
        {
            _isSwitchingSource = false;
        }

        PersistActiveSettings();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
        BehaviorChanged?.Invoke(this, EventArgs.Empty);
        CatalogThumbnailChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 解析当前有效的自定义画布背景色（默认透明时返回 null）.
    /// </summary>
    public Color? ResolveCanvasBackgroundColor()
    {
        if (
            !ActiveSettings.UseCustomCanvasTheme
            || ActiveSettings.CanvasTheme == ComicCanvasTheme.System
        )
        {
            return null;
        }

        if (
            ActiveSettings.CanvasTheme != ComicCanvasTheme.Custom
            && CanvasThemePresets.FirstOrDefault(p => p.Preset == ActiveSettings.CanvasTheme)
                is { } preset
        )
        {
            return preset.BackgroundColor.A == 0 ? null : preset.BackgroundColor;
        }

        Color color = Converters.Converter.ArgbUintToColor(
            ActiveSettings.CustomCanvasBackgroundColor
        );
        return color.A == 0 ? null : color;
    }

    private void SwitchActiveSettings(ComicReaderSettings next)
    {
        Unsubscribe(ActiveSettings);
        ActiveSettings = next;
        SyncHelperPropertiesFromActive();
        Subscribe(next);
    }

    private void SyncHelperPropertiesFromActive()
    {
        CustomCanvasBackgroundColor = Converters.Converter.ArgbUintToColor(
            ActiveSettings.CustomCanvasBackgroundColor
        );
    }

    private void Subscribe(ComicReaderSettings settings) =>
        settings.PropertyChanged += OnActiveSettingsPropertyChanged;

    private void Unsubscribe(ComicReaderSettings settings) =>
        settings.PropertyChanged -= OnActiveSettingsPropertyChanged;

    private void OnActiveSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        PersistActiveSettings();
        switch (e.PropertyName)
        {
            case nameof(ComicReaderSettings.UseCustomCanvasTheme):
            case nameof(ComicReaderSettings.CanvasTheme):
            case nameof(ComicReaderSettings.CustomCanvasBackgroundColor):
            case nameof(ComicReaderSettings.NightDimOpacity):
                ThemeChanged?.Invoke(this, EventArgs.Empty);
                break;
            case nameof(ComicReaderSettings.ShowCatalogThumbnails):
                CatalogThumbnailChanged?.Invoke(this, EventArgs.Empty);
                break;
            case nameof(ComicReaderSettings.ClickToScroll):
            case nameof(ComicReaderSettings.WheelScrollSpeed):
            case nameof(ComicReaderSettings.ShowBottomChapterTitle):
                BehaviorChanged?.Invoke(this, EventArgs.Empty);
                break;
            default:
                LayoutChanged?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private void PersistActiveSettings()
    {
        if (UseGlobalSettings)
        {
            _ = _settingsService.SaveToDiskAsync();
        }
        else if (!string.IsNullOrWhiteSpace(_comicId))
        {
            _ = SaveBookSettingsAsync();
        }
    }

    private Task SaveBookSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(_comicId) || _bookSettings is null)
        {
            return Task.CompletedTask;
        }

        string id = _comicId;
        ComicReaderSettings snapshot = _bookSettings.Clone();
        return _saveBookDebouncer.RunAsync(() =>
            _comicStoreService.SaveBookSettingsAsync(id, snapshot)
        );
    }

    private static uint ToArgb(Color c) =>
        ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    public void Dispose()
    {
        Unsubscribe(ActiveSettings);
        _saveBookDebouncer.Dispose();
    }
}
