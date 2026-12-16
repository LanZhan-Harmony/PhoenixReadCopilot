using System.Runtime.InteropServices;

namespace Mpv.Core.Interop;

/// <summary>
/// Mpv event log message.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 32)]
internal struct MpvEventLogMessage
{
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
    public readonly string Text => Marshal.PtrToStringUTF8(_textPtr) ?? string.Empty;

    /// <summary>
    /// <para>The same contents as the level field, but as a numeric ID.</para>
    /// <para>Since API version 1.6.</para>
    /// </summary>
    public MpvLogLevel LogLevel;
}
