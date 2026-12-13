using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadApi;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Helpers;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.ViewModels.Items;
using ZLogger;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 启动页视图模型.
/// </summary>
internal sealed partial class LoginWindowViewModel(
    IAuthenticationService authService,
    IAppLifecycleService lifecycleService,
    ILogger<LoginWindowViewModel> logger,
    DispatcherQueue dispatcherQueue
) : ViewModelBase
{
    private DispatcherTimer? _countdownTimer;
    private readonly IAuthenticationService _authService = authService;
    private readonly ILogger<LoginWindowViewModel> _logger = logger;
    private readonly DispatcherQueue _dispatcherQueue = dispatcherQueue;
    private readonly IAppLifecycleService _lifecycleService = lifecycleService;

    private CancellationTokenSource? _cancellationTokenSource;

    [ObservableProperty]
    public partial string Version { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ErrorTip { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsQRCodeLoading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PhoneMaxLength))]
    public partial LoginRegion? SelectedRegion { get; set; }

    public IReadOnlyList<LoginRegion> Regions { get; } = authService.GetLoginRegions();

    public int PhoneMaxLength =>
        SelectedRegion is { MaxLength: > 0 } ? SelectedRegion.MaxLength : 11;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSendCode))]
    public partial string PhoneNumber { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string VerificationCode { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSendCode))]
    [NotifyPropertyChangedFor(nameof(SendCodeButtonText))]
    public partial bool IsSmsSending { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSendCode))]
    [NotifyPropertyChangedFor(nameof(SendCodeButtonText))]
    public partial int SendCodeCountdown { get; set; }

    [ObservableProperty]
    public partial bool IsLoggingIn { get; set; }

    /// <summary>
    /// 是否可以发送验证码.
    /// </summary>
    public bool CanSendCode =>
        !IsSmsSending && SendCodeCountdown <= 0 && !string.IsNullOrWhiteSpace(PhoneNumber);

    /// <summary>
    /// 发送验证码按钮文字.
    /// </summary>
    public string SendCodeButtonText =>
        SendCodeCountdown > 0 ? $"{SendCodeCountdown}s" : Resources.GetVerificationCode;

    /// <summary>
    /// 二维码图片控件.
    /// </summary>
    public Image? QRCodeImage { get; private set; }

    /// <summary>
    /// 请求关闭视图或弹窗.
    /// </summary>
    public event EventHandler? RequestClose;

    /// <summary>
    /// 初始化视图模型.
    /// </summary>
    public async Task InitializeAsync(Image qrcodeImageControl)
    {
        Version = RuntimeHelper.AppVersion;
        if (SelectedRegion is null && Regions.Count > 0)
        {
            SelectedRegion = Regions.FirstOrDefault(r =>
                string.Equals(r.Code, "86", StringComparison.Ordinal)
            ) ?? Regions[0];
        }
        QRCodeImage = qrcodeImageControl;
        await ReloadQRCodeAsync();
    }

    public async Task ReloadQRCodeAsync()
    {
        if (_cancellationTokenSource is not null)
        {
            await _cancellationTokenSource.CancelAsync();
            _cancellationTokenSource.Dispose();
            _cancellationTokenSource = null;
        }

        _cancellationTokenSource = new CancellationTokenSource();
        CancellationToken ct = _cancellationTokenSource.Token;

        try
        {
            IsQRCodeLoading = true;
            ErrorTip = string.Empty;

            QrCodeLoginSession session = await _authService.CreateQrCodeLoginAsync(ct);
            if (session.QrCodeImageBytes is { Length: > 0 })
            {
                RenderQRCode(session.QrCodeImageBytes);
            }
            else
            {
                IsQRCodeLoading = false;
            }

            DateTimeOffset? expiresAt =
                session.ExpiresInSeconds > 0
                    ? DateTimeOffset.UtcNow.AddSeconds(session.ExpiresInSeconds)
                    : null;

            // 轮询检查扫码登录状态
            _ = Task.Run(
                async () =>
                {
                    while (!ct.IsCancellationRequested)
                    {
                        try
                        {
                            if (expiresAt.HasValue && DateTimeOffset.UtcNow >= expiresAt.Value)
                            {
                                _dispatcherQueue.TryEnqueue(() =>
                                {
                                    if (!ct.IsCancellationRequested)
                                    {
                                        _ = ReloadQRCodeAsync();
                                    }
                                });
                                break;
                            }

                            await Task.Delay(2000, ct);
                            if (ct.IsCancellationRequested)
                            {
                                break;
                            }

                            QrCodeCheckResult result = await _authService.CheckQrCodeStatusAsync(
                                session.Token,
                                ct
                            );
                            if (result.Status == QrCodeLoginStatus.Confirmed)
                            {
                                _dispatcherQueue.TryEnqueue(() =>
                                {
                                    RequestClose?.Invoke(this, EventArgs.Empty);
                                    _ = ItemServices.Account.InitializeAsync();
                                });
                                break;
                            }
                            if (result.Status == QrCodeLoginStatus.Expired)
                            {
                                _dispatcherQueue.TryEnqueue(() =>
                                {
                                    if (!ct.IsCancellationRequested)
                                    {
                                        _ = ReloadQRCodeAsync();
                                    }
                                });
                                break;
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }
                        catch (Exception ex)
                        {
                            _logger.ZLogWarning(ex, $"检查二维码状态异常");
                        }
                    }
                },
                ct
            );
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation
        }
        catch (Exception ex)
        {
            IsQRCodeLoading = false;
            ErrorTip = ex.Message;
            _logger.ZLogError(ex, $"获取扫码二维码失败.");
        }
    }

    [RelayCommand]
    private async Task SendVerificationCodeAsync()
    {
        if (SelectedRegion is null && Regions.Count > 0)
        {
            SelectedRegion = Regions.FirstOrDefault(r =>
                string.Equals(r.Code, "86", StringComparison.Ordinal)
            ) ?? Regions[0];
        }

        string phone = PhoneNumber.Trim();
        if (!IsValidPhoneNumber(phone))
        {
            ErrorTip = GetInvalidPhoneNumberTip();
            return;
        }

        try
        {
            IsSmsSending = true;
            ErrorTip = string.Empty;
            VerificationCodeResult result = await _authService.SendVerificationCodeAsync(
                phone,
                SelectedRegion
            );
            int wait = result.RetryAfterSeconds > 0 ? result.RetryAfterSeconds : 60;
            StartCountdown(wait);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"发送短信验证码失败");
            ErrorTip = ex.Message;
        }
        finally
        {
            IsSmsSending = false;
        }
    }

    private (int MinLength, int MaxLength) GetPhoneLengthRange() =>
        (
            SelectedRegion is { MinLength: > 0 } ? SelectedRegion.MinLength : 11,
            SelectedRegion is { MaxLength: > 0 } ? SelectedRegion.MaxLength : 11
        );

    private bool IsValidPhoneNumber(string phone)
    {
        if (string.IsNullOrWhiteSpace(phone) || !phone.All(char.IsAsciiDigit))
        {
            return false;
        }

        (int minLen, int maxLen) = GetPhoneLengthRange();
        return phone.Length >= minLen && phone.Length <= maxLen;
    }

    private string GetInvalidPhoneNumberTip()
    {
        (int minLen, int maxLen) = GetPhoneLengthRange();
        string lengthRange = minLen == maxLen ? minLen.ToString() : $"{minLen}-{maxLen}";
        return string.Format(Resources.InvalidPhoneNumberTipFormat, lengthRange);
    }

    private void StartCountdown(int seconds)
    {
        _countdownTimer?.Stop();
        SendCodeCountdown = seconds;
        _countdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdownTimer.Tick += (s, e) =>
        {
            SendCodeCountdown--;
            if (SendCodeCountdown <= 0)
            {
                _countdownTimer.Stop();
            }
        };
        _countdownTimer.Start();
    }

    [RelayCommand]
    private async Task LoginWithSmsAsync()
    {
        string phone = PhoneNumber.Trim();
        string code = VerificationCode.Trim();

        if (!IsValidPhoneNumber(phone))
        {
            ErrorTip = GetInvalidPhoneNumberTip();
            return;
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            ErrorTip = Resources.SmsCodeRequiredTip;
            return;
        }

        try
        {
            IsLoggingIn = true;
            ErrorTip = string.Empty;
            await _authService.LoginWithSmsAsync(phone, code, SelectedRegion);
            _dispatcherQueue.TryEnqueue(() =>
            {
                RequestClose?.Invoke(this, EventArgs.Empty);
                _ = ItemServices.Account.InitializeAsync();
            });
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"短信登录失败");
            ErrorTip = ex.Message;
        }
        finally
        {
            IsLoggingIn = false;
        }
    }

    [RelayCommand]
    private void SkipLogin()
    {
        if (_cancellationTokenSource is not null)
        {
            _cancellationTokenSource.Cancel();
            _cancellationTokenSource.Dispose();
            _cancellationTokenSource = null;
        }

        _countdownTimer?.Stop();
        RequestClose?.Invoke(this, EventArgs.Empty);
    }

    public void Exit(bool shouldRestart) => _ = ExitAsync(shouldRestart);

    public async Task ExitAsync(bool shouldRestart)
    {
        if (_cancellationTokenSource is not null)
        {
            await _cancellationTokenSource.CancelAsync();
            _cancellationTokenSource.Dispose();
            _cancellationTokenSource = null;
        }

        _countdownTimer?.Stop();

        if (shouldRestart)
        {
            _lifecycleService.Restart();
        }
    }

    public void RenderQRCode(byte[] imageData)
    {
        if (QRCodeImage is null)
        {
            return;
        }

        _dispatcherQueue.TryEnqueue(async () =>
        {
            using MemoryStream stream = new(imageData);
            BitmapImage bitmap = new();
            await bitmap.SetSourceAsync(stream.AsRandomAccessStream()).AsTask();
            QRCodeImage.Source = bitmap;
            IsQRCodeLoading = false;
        });
    }
}
