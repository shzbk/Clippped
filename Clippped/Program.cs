using System;
using System.Threading;
using System.Windows.Forms;

namespace Clippped;

internal static class Program
{
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    private static void Main()
    {
        // Single-instance guard — multiple listeners would race on each clipboard change.
        _singleInstanceMutex = new Mutex(true, "Clippped.SingleInstance.Mutex", out var createdNew);
        if (!createdNew)
        {
            return;
        }

        // ORDER MATTERS:
        //   1. SetUnhandledExceptionMode MUST run before any Control is created.
        //   2. WindowsFormsSynchronizationContext's ctor itself creates a Control,
        //      so it has to come AFTER step 1.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowFatal(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ShowFatal(ex);
        };

        // .NET Framework equivalent of ApplicationConfiguration.Initialize()
        // — that generated method is .NET 5+ only. SetHighDpiMode and
        // SetDefaultFont are also .NET Core / .NET 6+ only — we declare DPI
        // awareness via app.manifest instead, and Segoe UI is the default
        // font for WinForms 4.8 controls in practice anyway.
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        // Now safe to install the sync context (creates a parking Control).
        WindowsFormsSynchronizationContext.AutoInstall = true;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());

        try
        {
            using var ctx = new TrayApplicationContext();
            Application.Run(ctx);
        }
        finally
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
        }
    }

    private static void ShowFatal(Exception ex)
    {
        try
        {
            MessageBox.Show(
                $"Clippped hit an unexpected error and will exit:\n\n{ex}",
                "Clippped",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch { }
    }
}
