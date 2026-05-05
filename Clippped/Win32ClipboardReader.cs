using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Clippped;

/// <summary>
/// Reads raw bytes from the Windows clipboard for a named format, bypassing
/// .NET's <see cref="System.Windows.Forms.Clipboard.GetData(string)"/>.
///
/// Why we need this: in .NET 8, GetData("PNG") returns a MemoryStream whose
/// internal buffer is allocated to the right size but never populated —
/// producing files full of zero bytes. Reading the HGLOBAL directly via
/// Win32 avoids that path entirely and gives us the bytes the source app
/// actually placed on the clipboard.
///
/// READ-ONLY: this class only opens, reads, and closes — never SetClipboard,
/// never EmptyClipboard.
/// </summary>
internal static class Win32ClipboardReader
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint uFormat);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string lpszFormat);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr GlobalSize(IntPtr hMem);

    /// <summary>
    /// Returns the raw byte payload for the given clipboard format name, or
    /// <c>null</c> if the format isn't on the clipboard or can't be read.
    /// Does not throw for the common transient case where another process
    /// has the clipboard open — caller can retry.
    /// </summary>
    public static byte[]? ReadFormatBytes(string formatName)
    {
        var formatId = RegisterClipboardFormatW(formatName);
        if (formatId == 0) return null;

        if (!IsClipboardFormatAvailable(formatId)) return null;

        // Brief retry loop for OpenClipboard contention.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    var hData = GetClipboardData(formatId);
                    if (hData == IntPtr.Zero) return null;

                    var size = (long)(ulong)GlobalSize(hData);
                    if (size <= 0) return null;

                    var pData = GlobalLock(hData);
                    if (pData == IntPtr.Zero) return null;

                    try
                    {
                        // GlobalSize may round up to allocation granularity;
                        // we trim trailing zeros only if they're clearly
                        // padding past a known image terminator. For PNG
                        // we can rely on the IEND chunk; for safety we just
                        // return everything and let the caller validate.
                        var buffer = new byte[size];
                        Marshal.Copy(pData, buffer, 0, (int)Math.Min(size, int.MaxValue));
                        return buffer;
                    }
                    finally
                    {
                        GlobalUnlock(hData);
                    }
                }
                finally
                {
                    CloseClipboard();
                }
            }

            Thread.Sleep(40 * (attempt + 1));
        }

        return null;
    }
}
