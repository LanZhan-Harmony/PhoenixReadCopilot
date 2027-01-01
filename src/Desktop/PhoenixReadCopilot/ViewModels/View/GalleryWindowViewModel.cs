using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.Storage.Pickers;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Services;
using PhoenixReadCopilot.Strings;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.System.UserProfile;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 图片库页面视图模型.
/// </summary>
internal sealed partial class GalleryWindowViewModel : ViewModelBase
{
    private readonly IWindowService _windowService;
    private readonly INotificationService _notificationService;
    private readonly IPathService _pathService = Ioc.Default.GetRequiredService<IPathService>();
    private readonly HttpClient _httpClient;

    [ObservableProperty]
    public partial List<Uri> Images { get; set; }

    [ObservableProperty]
    public partial bool IsGroup { get; set; }

    [ObservableProperty]
    public partial bool IsMenuHide { get; set; }

    [ObservableProperty]
    public partial Uri SelectedImage { get; set; }

    public GalleryWindowViewModel(
        Uri image,
        List<Uri> images,
        IWindowService windowService,
        INotificationService notificationService,
        IHttpClientFactory httpClientFactory
    )
    {
        SelectedImage = image;
        Images = images;
        IsGroup = Images.Count > 1;
        IsMenuHide = false;
        _windowService = windowService;
        _notificationService = notificationService;
        _httpClient = httpClientFactory.CreateClient(ImageCacheService.HttpClientName);
    }

    public void ChangeImage(Uri? image)
    {
        if (image is null || SelectedImage == image)
        {
            return;
        }

        SelectedImage = image;
    }

    [RelayCommand]
    private void NextImage()
    {
        int index = Images.ToList().IndexOf(SelectedImage);
        if (index == Images.Count - 1)
        {
            return;
        }

        index++;
        ChangeImage(Images.ElementAt(index));
    }

    [RelayCommand]
    private void PreviousImage()
    {
        int index = Images.ToList().IndexOf(SelectedImage);
        if (index == 0)
        {
            return;
        }

        index--;
        ChangeImage(Images.ElementAt(index));
    }

    [RelayCommand]
    private void CopyImage()
    {
        if (SelectedImage is null)
        {
            return;
        }

        DataPackage dp = new();
        dp.SetWebLink(SelectedImage);
        dp.SetBitmap(RandomAccessStreamReference.CreateFromUri(SelectedImage));
        Clipboard.SetContent(dp);
        _notificationService.ShowInAppNotification(Resources.Copied, NotificationType.Success);
    }

    [RelayCommand]
    private async Task SaveImageAsync()
    {
        if (SelectedImage is null)
        {
            return;
        }

        string fileName = Path.GetFileName(SelectedImage.AbsolutePath);
        string extension = Path.GetExtension(fileName);
        FileSavePicker savePicker = new(_windowService.GetActiveWindowId() ?? default)
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
            SuggestedFileName = fileName,
        };

        savePicker.FileTypeChoices.Add(
            string.Format(
                Resources.GalleryImageTitleFormat,
                extension.TrimStart('.').ToUpperInvariant()
            ),
            [extension]
        );
        PickFileResult? file = await savePicker.PickSaveFileAsync();
        if (file is null)
        {
            return;
        }

        using HttpResponseMessage response = await _httpClient.GetAsync(
            SelectedImage,
            HttpCompletionOption.ResponseHeadersRead
        );
        await using FileStream fileStream = new(
            file.Path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous
        );
        await response.Content.CopyToAsync(fileStream);
        _notificationService.ShowInAppNotification(Resources.Saved, NotificationType.Success);
    }

    public async Task SetWallPaperOrLockScreenAsync(bool isWallPaper)
    {
        if (SelectedImage is null)
        {
            return;
        }

        UserProfilePersonalizationSettings profileSettings =
            UserProfilePersonalizationSettings.Current;
        string fileName = Path.GetFileName(SelectedImage.AbsolutePath);
        string tempFolder = Path.Combine(_pathService.TempFolderPath, "TempImages");
        Directory.CreateDirectory(tempFolder);
        string filePath = Path.Combine(tempFolder, fileName);
        using HttpResponseMessage response = await _httpClient.GetAsync(
            SelectedImage,
            HttpCompletionOption.ResponseHeadersRead
        );
        await using FileStream fileStream = new(
            filePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous
        );
        await response.Content.CopyToAsync(fileStream);

        StorageFile file = await StorageFile.GetFileFromPathAsync(filePath);
        bool result = isWallPaper
            ? await profileSettings.TrySetWallpaperImageAsync(file)
            : await profileSettings.TrySetLockScreenImageAsync(file);
        if (result)
        {
            _notificationService.ShowInAppNotification(
                Resources.SetSucceed,
                NotificationType.Success
            );
        }
        else
        {
            _notificationService.ShowInAppNotification(Resources.SetFailed, NotificationType.Error);
        }
    }
}
