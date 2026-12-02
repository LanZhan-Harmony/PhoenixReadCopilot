using System.Diagnostics;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using PhoenixReadCopilot.Contracts.Services;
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

    public UpdateWindow(GitHubUpdater updater, AppRelease release)
    {
        _updater = updater;
        _release = release;

        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        IsMaximizable = false;
        IsMinimizable = true;
        IsResizable = false;

        Width = 720;
        Height = 460;

        Title = Resources.AppName;
        RootGrid.RequestedTheme = _themeSelectorService.RequestedElementTheme;

        this.CenterOnScreen();
        AppWindow.SetIcon("Assets/Logo/Icon.ico");
        SetTitleBar(TitleBar);
        _windowService.RegisterWindow(this);

        Closed += OnClosed;
        StartDownload();
    }

    private void StartDownload()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        _stagedUpdate = null;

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
            if (result.Outcome == UpdateOutcome.Staged && result.Staged is not null)
            {
                _stagedUpdate = result.Staged;
                ShowCompletedState();
            }
            else
            {
                ShowErrorState(result.ErrorMessage ?? "未知错误");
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
                ShowErrorState("无法启动更新替换进程。");
            }

            return;
        }

        StartDownload();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        Close();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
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
