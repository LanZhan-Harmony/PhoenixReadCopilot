using System.Runtime.InteropServices;
using System.Text;

namespace Mpv.Core.Interop;

/// <summary>
/// Mpv event log message.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 32)]
internal struct MpvEventLogMessage
{
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true
    );

    internal nint _prefixPtr;

    /// <summary>
    /// <para>The module prefix, identifies the sender of the message. As a special</para>
    /// <para>case, if the message buffer overflows, this will be set to the string</para>
    /// <para>&quot;overflow&quot; (which doesn't appear as prefix otherwise), and the text</para>
    /// <para>field will contain an informative message.</para>
    /// </summary>
    public readonly string Prefix => Marshal.PtrToStringUTF8(_prefixPtr) ?? string.Empty;

    internal nint _levelPtr;

    /// <summary>
    /// <para>The log level as string. See mpv_request_log_messages() for possible</para>
    /// <para>values. The level &quot;no&quot; is never used here.</para>
    /// </summary>
    public readonly string Level => Marshal.PtrToStringUTF8(_levelPtr) ?? string.Empty;

    internal nint _textPtr;

    /// <summary>
    /// <para>The log message. It consists of 1 line of text, and is terminated with</para>
    /// <para>a newline character. (Before API version 1.6, it could contain multiple</para>
    /// <para>or partial lines.)</para>
    /// </summary>
    public readonly string Text => DecodeUtf8OrAnsi(_textPtr);

    /// <summary>
    /// <para>The same contents as the level field, but as a numeric ID.</para>
    /// <para>Since API version 1.6.</para>
    /// </summary>
    public MpvLogLevel LogLevel;

    // mpv 部分底层 Windows API 错误信息使用系统 ANSI 代码页（如 GBK）输出，严格 UTF-8 失败时回退 ANSI 解码
    private static string DecodeUtf8OrAnsi(nint ptr)
    {
        if (ptr == nint.Zero)
        {
            return string.Empty;
        }

        ReadOnlySpan<byte> bytes = MemoryMarshal.CreateReadOnlySpanFromNullTerminated((byte*)ptr);
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Marshal.PtrToStringAnsi(ptr) ?? string.Empty;
        }
    }
}
