using System.Reflection;
using System.Runtime.InteropServices;

namespace Mpv.Core.Interop;

internal static class MpvImportResolver
{
    private static readonly Dictionary<string, nint> _libraryHandles = [];
    private static string? _mpvDllPath;
    private static bool _isInitialized;

    public static void Initialize(string mpvDllPath)
    {
        if (_isInitialized && mpvDllPath == _mpvDllPath)
        {
            return;
        }

        if (!_isInitialized)
        {
            NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), ImportResolver);
        }

        if (_libraryHandles.TryGetValue("mpv", out nint value))
        {
            NativeLibrary.Free(value);
            _libraryHandles.Remove("mpv");
        }

        _mpvDllPath = mpvDllPath;
        _isInitialized = true;
    }

    private static nint ImportResolver(
        string libraryName,
        Assembly assembly,
        DllImportSearchPath? searchPath
    )
    {
        if (libraryName != Constants.MpvLibraryName)
        {
            return 0;
        }

        if (_libraryHandles.TryGetValue(libraryName, out nint handle))
        {
            return handle;
        }

        string fileName = string.IsNullOrEmpty(_mpvDllPath) ? "libmpv-2.dll" : _mpvDllPath;
        _libraryHandles[libraryName] = NativeLibrary.Load(fileName, assembly, searchPath);
        return _libraryHandles[libraryName];
    }
}
