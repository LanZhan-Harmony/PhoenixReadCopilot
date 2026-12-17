using System.Diagnostics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Updater;
using PhoenixReadCopilot.Updater.Enums;
using PhoenixReadCopilot.Updater.Models;
using WinUIEx;
using ZLogger;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 独立的应用更新下载窗口，允许用户在下载更新的同时继续使用主应用.
/// </summary>
public sealed partial class UpdateWindow : WindowEx
{
    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService =
        Ioc.Default.GetRequiredService<IWindowService>();
    private readonly IThemeSelectorService _themeSelectorService =
        Ioc.Default.GetRequiredService<IThemeSelectorService>();
    private readonly ILogger<UpdateWindow> _logger = Ioc.Default.GetRequiredService<
        ILogger<UpdateWindow>
    >();

    private readonly GitHubUpdater _updater;
    private readonly AppRelease _release;
    private CancellationTokenSource? _cts;
    private StagedUpdateInfo? _stagedUpdate;
    private bool _handoffLaunched;
    private bool _forceClose;
    private bool _isConfirmingClose;
    private bool _isErrorState;

    public UpdateWindow(GitHubUpdater updater, AppRelease release)
    {
        _updater = updater;
        _release = release;

        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.SetIcon("Assets/Logo/UpdaterIcon.ico");
        IsMaximizable = false;
        IsMinimizable = true;
        IsResizable = false;

        RootGrid.RequestedTheme = _themeSelectorService.RequestedElementTheme;

        this.CenterOnScreen();
        _windowContextMenu = new WindowContextMenu(this);
        _windowService.RegisterWindow(this);

        AppWindow.Closing += OnAppWindowClosing;
        Closed += OnClosed;
        StartDownload();
    }

    private void StartDownload()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        _stagedUpdate = null;
        _isErrorState = false;

        StatusTextBlock.Text = string.Format(Resources.UpdateDownloadingFormat, _release.Version);
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadProgressBar.IsIndeterminate = true;
        DownloadProgressBar.Value = 0;
        PercentTextBlock.Text = "0%";
        SpeedTextBlock.Text = Resources.UpdatePreparingMirror;
        PrimaryActionButton.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Visible;

        CancellationToken ct = _cts.Token;
        _ = RunDownloadAsync(ct);
    }

    private async Task RunDownloadAsync(CancellationToken ct)
    {
        long lastBytes = 0;
        Stopwatch speedWatch = Stopwatch.StartNew();
        string lastSpeedText = Resources.UpdatePreparingMirror;

        Progress<(long Downloaded, long Total)> progress = new(p =>
        {
            double elapsedSec = speedWatch.Elapsed.TotalSeconds;
            if (elapsedSec >= 0.3)
            {
                long delta = p.Downloaded - lastBytes;
                double bytesPerSec = delta / elapsedSec;
                lastBytes = p.Downloaded;
                speedWatch.Restart();
                lastSpeedText = FormatSpeed(bytesPerSec);
            }

            string speedSnapshot = lastSpeedText;
            DispatcherQueue.TryEnqueue(() =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (p.Total > 0)
                {
                    double percent = Math.Clamp((double)p.Downloaded / p.Total * 100.0, 0, 100);
                    DownloadProgressBar.IsIndeterminate = false;
                    DownloadProgressBar.Value = percent;
                    PercentTextBlock.Text = $"{percent:F0}%";
                }
                else
                {
                    DownloadProgressBar.IsIndeterminate = true;
                    PercentTextBlock.Text = $"{p.Downloaded / 1024d / 1024d:F1} MB";
                }

                SpeedTextBlock.Text = speedSnapshot;
            });
        });

        PrepareUpdateResult result;
        try
        {
            string targetDir = AppContext.BaseDirectory;
            result = await Task.Run(
                () =>
                    UpdateApplier.DownloadAndPrepareAsync(
                        _updater,
                        _release,
                        targetDir,
                        progress,
                        ct: ct
                    ),
                ct
            );
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"下载更新时发生异常.");
            result = new PrepareUpdateResult(UpdateOutcome.Failed, ErrorMessage: ex.Message);
        }

        if (ct.IsCancellationRequested)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(() =>
        {
            if (result is { Outcome: UpdateOutcome.Staged, Staged: not null })
            {
                _stagedUpdate = result.Staged;
                ShowCompletedState();
            }
            else
            {
                ShowErrorState(result.ErrorMessage ?? Resources.UnknownError);
            }
        });
    }

    private void ShowCompletedState()
    {
        BringWindowToFront();

        ProgressPanel.Visibility = Visibility.Collapsed;
        StatusTextBlock.Text = string.Format(
            Resources.UpdateDownloadCompletedFormat,
            _release.Version
        );
        PrimaryActionButton.Content = Resources.RestartAndUpdate;
        PrimaryActionButton.Visibility = Visibility.Visible;
        CancelButton.Visibility = Visibility.Collapsed;
    }

    private void ShowErrorState(string errorMessage)
    {
        _isErrorState = true;
        ProgressPanel.Visibility = Visibility.Collapsed;
        StatusTextBlock.Text = string.Format(Resources.UpdateFailedFormat, errorMessage);
        PrimaryActionButton.Content = Resources.Retry;
        PrimaryActionButton.Visibility = Visibility.Visible;
        CancelButton.Visibility = Visibility.Visible;
    }

    private void BringWindowToFront()
    {
        try
        {
            if (WindowState == WindowState.Minimized)
            {
                this.Restore();
            }

            AppWindow.MoveInZOrderAtTop();
            Activate();
        }
        catch { }
    }

    private void OnPrimaryActionClick(object sender, RoutedEventArgs e)
    {
        if (_stagedUpdate is not null)
        {
            if (UpdateApplier.LaunchHandoff(_stagedUpdate))
            {
                _handoffLaunched = true;
                _logger.ZLogInformation($"更新已准备就绪，退出应用进行替换.");
                Application.Current.Exit();
            }
            else
            {
                _stagedUpdate = null;
                ShowErrorState(Resources.StartUpdaterProcessFailed);
            }

            return;
        }

        StartDownload();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _forceClose = true;
        _cts?.Cancel();
        Close();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_forceClose || _handoffLaunched || _isErrorState)
        {
            return;
        }

        args.Cancel = true;
        _ = ConfirmAndCloseAsync();
    }

    private async Task ConfirmAndCloseAsync()
    {
        if (_isConfirmingClose)
        {
            return;
        }

        _isConfirmingClose = true;
        try
        {
            ContentDialog dialog = new()
            {
                Title = Resources.CancelUpdateConfirmTitle,
                Content = Resources.CancelUpdateConfirmContent,
                PrimaryButtonText = Resources.Confirm,
                CloseButtonText = Resources.Cancel,
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = RootGrid.XamlRoot,
                RequestedTheme = RootGrid.RequestedTheme,
                Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style,
            };
            DialogHelper.EnableLightDismiss(dialog);

            ContentDialogResult result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                _forceClose = true;
                _cts?.Cancel();
                Close();
            }
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"显示取消更新确认框失败.");
        }
        finally
        {
            _isConfirmingClose = false;
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        AppWindow.Closing -= OnAppWindowClosing;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _windowService.UnregisterWindow(this);

        if (!_handoffLaunched)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(500);
                UpdateApplier.CleanupTempUpdateDirectories();
            });
        }
    }

    private static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond < 0)
        {
            bytesPerSecond = 0;
        }

        if (bytesPerSecond >= 1024 * 1024)
        {
            return $"{bytesPerSecond / 1024 / 1024:F2} MB/s";
        }

        if (bytesPerSecond >= 1024)
        {
            return $"{bytesPerSecond / 1024:F1} KB/s";
        }

        return $"{bytesPerSecond:F0} B/s";
    }
}
