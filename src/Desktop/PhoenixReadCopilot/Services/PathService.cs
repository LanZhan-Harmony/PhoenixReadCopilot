using System.Runtime.InteropServices;
using Microsoft.Windows.Storage;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Helpers;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace PhoenixReadCopilot.Services;

internal class PathService : IPathService
{
    /// <inheritdoc/>
    public string RootFolderPath { get; }

    /// <inheritdoc/>
    public string SettingsFolderPath { get; }

    /// <inheritdoc/>
    public string LogFolderPath { get; }

    /// <inheritdoc/>
    public string TempFolderPath { get; }

    /// <inheritdoc/>
    public string CacheFolderPath { get; }

    /// <inheritdoc/>
    public string AuthFolderPath { get; }

    /// <inheritdoc/>
    public string MediaFolderPath { get; }

    /// <inheritdoc/>
    public string ImageCacheFolderPath { get; }

    /// <inheritdoc/>
    public string UsersFolderPath { get; }

    /// <inheritdoc/>
    public string SystemDownloadsFolder { get; }

    public PathService()
    {
        RootFolderPath = GetApplicationDataRoot();
        SettingsFolderPath = Path.Combine(RootFolderPath, "Settings");
        LogFolderPath = Path.Combine(RootFolderPath, "Logs");
        TempFolderPath = Path.Combine(RootFolderPath, "Temp");
        CacheFolderPath = Path.Combine(RootFolderPath, "Cache");
        AuthFolderPath = Path.Combine(RootFolderPath, "Auth");
        MediaFolderPath = Path.Combine(CacheFolderPath, "Media");
        ImageCacheFolderPath = Path.Combine(CacheFolderPath, "Image");
        UsersFolderPath = Path.Combine(RootFolderPath, "Users");
        SystemDownloadsFolder = GetSystemDownloadsFolder();

        EnsureDirectoryExists();
    }

    /// <inheritdoc/>
    public string GetUserFolderPath(string userKey, string category)
    {
        string safeUser = SanitizePathSegment(userKey, "anonymous");
        string safeCategory = SanitizePathSegment(category, "Default");
        string dir = Path.Combine(UsersFolderPath, safeUser, safeCategory);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string SanitizePathSegment(string? segment, string fallback)
    {
        if (string.IsNullOrWhiteSpace(segment))
        {
            return fallback;
        }

        char[] invalidChars = Path.GetInvalidFileNameChars();
        char[] chars = segment.Trim().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] == '/' || chars[i] == '\\' || Array.IndexOf(invalidChars, chars[i]) >= 0)
            {
                chars[i] = '_';
            }
        }

        string sanitized = new(chars);
        return string.IsNullOrWhiteSpace(sanitized) ? fallback : sanitized;
    }

    /// <inheritdoc/>
    public async Task ClearAllData()
    {
        if (RuntimeHelper.IsMSIX)
        {
            try
            {
                await ApplicationData.GetDefault().ClearAsync(ApplicationDataLocality.Local);
            }
            catch
            {
                Directory.Delete(RootFolderPath, true);
            }
            return;
        }

        try
        {
            Directory.Delete(RootFolderPath, true);
        }
        catch { }
    }

    private void EnsureDirectoryExists()
    {
        Directory.CreateDirectory(RootFolderPath);
        Directory.CreateDirectory(SettingsFolderPath);
        Directory.CreateDirectory(LogFolderPath);
        Directory.CreateDirectory(TempFolderPath);
        Directory.CreateDirectory(CacheFolderPath);
        Directory.CreateDirectory(AuthFolderPath);
        Directory.CreateDirectory(MediaFolderPath);
        Directory.CreateDirectory(ImageCacheFolderPath);
        Directory.CreateDirectory(UsersFolderPath);
    }

    private static string GetSystemDownloadsFolder()
    {
        HRESULT hr = PInvoke.SHGetKnownFolderPath(
            PInvoke.FOLDERID_Downloads,
            0,
            null,
            out CoTaskMemFreePWSTRSafeHandle pszPath
        );
        using (pszPath)
        {
            if (hr.Succeeded && pszPath is not null && !pszPath.IsInvalid)
            {
                string? path = Marshal.PtrToStringUni(pszPath.DangerousGetHandle());
                if (!string.IsNullOrWhiteSpace(path))
                {
                    return path;
                }
            }
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads"
        );
    }

    private static string GetApplicationDataRoot()
    {
        if (RuntimeHelper.IsMSIX)
        {
            string packagedPath = ApplicationData.GetDefault().LocalFolder.Path;
            try
            {
                Directory.CreateDirectory(packagedPath);
                using FileStream fs = File.Create(
                    Path.Combine(packagedPath, Path.GetRandomFileName()),
                    1,
                    FileOptions.DeleteOnClose
                );
                return packagedPath;
            }
            catch
            {
                string appDataPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PhoenixReadCopilot"
                );
                return appDataPath;
            }
        }

        string portablePath = Path.Combine(AppContext.BaseDirectory, "AppData");
        try
        {
            Directory.CreateDirectory(portablePath);
            using FileStream fs = File.Create(
                Path.Combine(portablePath, Path.GetRandomFileName()),
                1,
                FileOptions.DeleteOnClose
            );
            return portablePath;
        }
        catch
        {
            string appDataPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PhoenixReadCopilot"
            );
            return appDataPath;
        }
    }
}
