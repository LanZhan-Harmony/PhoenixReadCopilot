using System.Reflection;
using Windows.ApplicationModel;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// 运行环境辅助类.
/// </summary>
internal static class RuntimeHelper
{
    /// <summary>
    /// 是否运行在 MSIX 打包环境下.
    /// </summary>
    public static bool IsMSIX { get; } = GetIsMSIX();

    /// <summary>
    /// 应用版本.
    /// </summary>
    public static string AppVersion { get; } = GetAppVersion();

    private static bool GetIsMSIX()
    {
        uint length = 0;
        return PInvoke.GetCurrentPackageFullName(ref length, [])
            != WIN32_ERROR.APPMODEL_ERROR_NO_PACKAGE;
    }

    private static string GetAppVersion()
    {
        if (IsMSIX)
        {
            PackageVersion appVersion = Package.Current.Id.Version;
            return $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}.{appVersion.Revision}";
        }

        Version? version = Assembly.GetEntryAssembly()?.GetName().Version
            ?? Assembly.GetExecutingAssembly().GetName().Version;
        return $"{version?.Major}.{version?.Minor}.{version?.Build}.{version?.Revision}";
    }
}
