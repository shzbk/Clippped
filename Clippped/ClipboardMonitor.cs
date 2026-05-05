using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Clippped;

/// <summary>
/// Hidden message-only window that subscribes to the Win32 clipboard format
/// listener chain. Raises <see cref="ClipboardChanged"/> on the UI thread
/// whenever the clipboard contents change.
///
/// We use AddClipboardFormatListener (Vista+) instead of the legacy
/// SetClipboardViewer chain — it's event-driven, single-call registration,
/// and Windows manages the notification routing for us. No polling.
/// </summary>
internal sealed class ClipboardMonitor : NativeWindow, IDisposable
{
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    public event EventHandler? ClipboardChanged;

    private bool _registered;
    private bool _disposed;

    public ClipboardMonitor()
    {
        // HWND_MESSAGE = -3. Creates a message-only window: invisible, never
        // enumerated, and never given focus — perfect for a passive listener.
        var cp = new CreateParams
        {
            Caption = "ClipppedMessageWindow",
            Parent = new IntPtr(-3),
        };
        CreateHandle(cp);

        if (!AddClipboardFormatListener(Handle))
        {
            var err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"AddClipboardFormatListener failed (Win32 error {err}).");
        }

        _registered = true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLIPBOARDUPDATE)
        {
            // Fire-and-forget on UI thread; handler is responsible for any heavy work.
            ClipboardChanged?.Invoke(this, EventArgs.Empty);
        }

        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_registered && Handle != IntPtr.Zero)
        {
            RemoveClipboardFormatListener(Handle);
            _registered = false;
        }

        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }

        GC.SuppressFinalize(this);
    }
}
