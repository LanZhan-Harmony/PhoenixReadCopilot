using PhoenixReadCopilot.Strings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Variant;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.PropertiesSystem;

namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// 非打包应用身份标识（AUMID）与开始菜单快捷方式辅助类.
/// </summary>
internal static unsafe class AppIdentityHelper
{
    /// <summary>
    /// 应用统一 AUMID.
    /// </summary>
    internal const string AppUserModelId = "PhoenixReadCopilot";

    /// <summary>
    /// 在非打包运行时为当前进程设置 AUMID 并确保开始菜单快捷方式存在，以便 SMTC 正确识别应用名与图标.
    /// </summary>
    internal static void EnsureUnpackagedIdentity()
    {
        if (RuntimeHelper.IsMSIX)
        {
            return;
        }

        try
        {
            _ = PInvoke.SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        }
        catch
        {
            // 非关键路径，忽略快捷方式创建或 AUMID 注册异常以免阻塞启动.
        }
    }

    /// <summary>
    /// 检查指向当前程序的开始菜单快捷方式是否已存在.
    /// </summary>
    internal static bool HasStartMenuShortcut()
    {
        string? exePath = Environment.ProcessPath;
        string? shortcutPath = GetStartMenuShortcutPath();
        return !string.IsNullOrEmpty(exePath)
            && !string.IsNullOrEmpty(shortcutPath)
            && File.Exists(shortcutPath)
            && ShortcutMatchesTarget(shortcutPath, exePath);
    }

    /// <summary>
    /// 删除当前程序的开始菜单快捷方式.
    /// </summary>
    internal static void DeleteStartMenuShortcut()
    {
        string? shortcutPath = GetStartMenuShortcutPath();
        if (!string.IsNullOrEmpty(shortcutPath) && File.Exists(shortcutPath))
        {
            File.Delete(shortcutPath);
        }
    }

    internal static void EnsureStartMenuShortcut()
    {
        string? exePath = Environment.ProcessPath;
        string? shortcutPath = GetStartMenuShortcutPath();
        if (string.IsNullOrEmpty(exePath) || string.IsNullOrEmpty(shortcutPath))
        {
            return;
        }

        if (File.Exists(shortcutPath) && ShortcutMatchesTarget(shortcutPath, exePath))
        {
            return;
        }

        HRESULT hr = PInvoke.CoCreateInstance(
            typeof(ShellLink).GUID,
            null,
            CLSCTX.CLSCTX_INPROC_SERVER,
            out IShellLinkW* shellLink
        );
        if (hr.Failed || shellLink is null)
        {
            return;
        }

        try
        {
            shellLink->SetPath(exePath);
            shellLink->SetWorkingDirectory(AppContext.BaseDirectory);
            shellLink->SetIconLocation(exePath, 0);

            Guid propStoreIid = typeof(IPropertyStore).GUID;
            void* propStorePtr = null;
            if (
                shellLink->QueryInterface(&propStoreIid, &propStorePtr).Succeeded
                && propStorePtr is not null
            )
            {
                IPropertyStore* propertyStore = (IPropertyStore*)propStorePtr;
                try
                {
                    fixed (char* pAumid = AppUserModelId)
                    {
                        PROPVARIANT pv = default;
                        pv.Anonymous.Anonymous.vt = VARENUM.VT_LPWSTR;
                        pv.Anonymous.Anonymous.Anonymous.pwszVal = new PWSTR(pAumid);
                        propertyStore->SetValue(PInvoke.PKEY_AppUserModel_ID, pv);
                        propertyStore->Commit();
                    }
                }
                finally
                {
                    propertyStore->Release();
                }
            }

            Guid persistIid = typeof(IPersistFile).GUID;
            void* persistPtr = null;
            if (
                shellLink->QueryInterface(&persistIid, &persistPtr).Succeeded
                && persistPtr is not null
            )
            {
                IPersistFile* persistFile = (IPersistFile*)persistPtr;
                try
                {
                    persistFile->Save(shortcutPath, true);
                }
                finally
                {
                    persistFile->Release();
                }
            }
        }
        finally
        {
            shellLink->Release();
        }
    }

    private static string? GetStartMenuShortcutPath()
    {
        string programsDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        return string.IsNullOrEmpty(programsDir)
            ? null
            : Path.Combine(programsDir, $"{Resources.AppName}.lnk");
    }

    private static bool ShortcutMatchesTarget(string shortcutPath, string exePath)
    {
        HRESULT hr = PInvoke.CoCreateInstance(
            typeof(ShellLink).GUID,
            null,
            CLSCTX.CLSCTX_INPROC_SERVER,
            out IShellLinkW* shellLink
        );
        if (hr.Failed || shellLink is null)
        {
            return false;
        }

        try
        {
            Guid persistIid = typeof(IPersistFile).GUID;
            void* persistPtr = null;
            if (shellLink->QueryInterface(&persistIid, &persistPtr).Failed || persistPtr is null)
            {
                return false;
            }

            IPersistFile* persistFile = (IPersistFile*)persistPtr;
            try
            {
                persistFile->Load(shortcutPath, STGM.STGM_READ);
            }
            finally
            {
                persistFile->Release();
            }

            char* buffer = stackalloc char[260];
            shellLink->GetPath(buffer, 260, null, 0);
            string existingTarget = new(buffer);
            return string.Equals(existingTarget, exePath, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
        finally
        {
            shellLink->Release();
        }
    }
}
