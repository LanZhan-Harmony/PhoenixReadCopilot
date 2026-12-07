using Microsoft.Windows.Storage;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Helpers;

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
    public string UsersFolderPath { get; }

    public PathService()
    {
        RootFolderPath = GetApplicationDataRoot();
        SettingsFolderPath = Path.Combine(RootFolderPath, "Settings");
        LogFolderPath = Path.Combine(RootFolderPath, "Logs");
        TempFolderPath = Path.Combine(RootFolderPath, "Temp");
        CacheFolderPath = Path.Combine(RootFolderPath, "Cache");
        AuthFolderPath = Path.Combine(RootFolderPath, "Auth");
        MediaFolderPath = Path.Combine(CacheFolderPath, "Media");
        UsersFolderPath = Path.Combine(RootFolderPath, "Users");

        EnsureDirectoryExists();
    }

    /// <inheritdoc/>
    public string GetUserFolderPath(string userKey, string category)
    {
        string safeUser = string.IsNullOrWhiteSpace(userKey) ? "anonymous" : userKey;
        string dir = Path.Combine(UsersFolderPath, safeUser, category);
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <inheritdoc/>
    public async Task ClearAllData()
    {
        try
        {
            if (RuntimeHelper.IsMSIX)
            {
                await ApplicationData.GetDefault().ClearAsync(ApplicationDataLocality.Local);
            }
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
        Directory.CreateDirectory(UsersFolderPath);
    }

    private static string GetApplicationDataRoot()
    {
        if (RuntimeHelper.IsMSIX)
        {
            return ApplicationData.GetDefault().LocalFolder.Path;
        }

        string? localAppData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData
        );
        return Path.Combine(localAppData, "PhoenixReadCopilot");
    }
}
