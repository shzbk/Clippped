using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Clippped;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly AppSettings _settings;
    private readonly ClipboardImageHandler _handler;
    private readonly SynchronizationContext _uiContext;
    private ClipboardMonitor? _monitor;
    private SettingsForm? _settingsForm;

    public TrayApplicationContext()
    {
        // Capture the UI sync context up front — we need it to marshal
        // background-thread callbacks (ImageSaved) back to the UI thread
        // before touching NotifyIcon.
        _uiContext = SynchronizationContext.Current
                     ?? throw new InvalidOperationException("WinForms sync context not initialized.");

        _settings = AppSettings.Load();
        _handler = new ClipboardImageHandler(_settings);
        _handler.ImageSaved += OnImageSaved;
        _handler.Error += OnError;

        _toggleItem = new ToolStripMenuItem(
            _settings.MonitoringEnabled ? "Pause monitoring" : "Resume monitoring",
            image: null,
            OnToggleMonitoring)
        {
            Checked = _settings.MonitoringEnabled,
            CheckOnClick = false,
        };

        var openLastItem = new ToolStripMenuItem("Open last image", image: null, OnOpenLastImage);

        var menu = new ContextMenuStrip { ShowImageMargin = false };
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open save folder", image: null, OnOpenFolder);
        menu.Items.Add(openLastItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings…", image: null, OnOpenSettings);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", image: null, OnExit);

        // Disable "Open last image" until something has been saved this session.
        menu.Opening += (_, _) => openLastItem.Enabled = _handler.LastSavedPath is not null && File.Exists(_handler.LastSavedPath);

        _trayIcon = new NotifyIcon
        {
            Icon = LoadTrayIcon(),
            Visible = true,
            Text = "Clippped — clipboard image saver",
            ContextMenuStrip = menu,
        };
        _trayIcon.DoubleClick += OnOpenFolder;
        UpdateTooltip();

        if (_settings.MonitoringEnabled)
        {
            StartMonitoring();
        }

        // Reflect persisted "Run on Windows startup" preference into the
        // registry on each launch — useful if the user copied/moved the EXE
        // since the last time they enabled it (path needs to be refreshed).
        try
        {
            if (_settings.RunOnStartup)
            {
                StartupManager.SetEnabled(true);
            }
        }
        catch
        {
            // Non-fatal — settings UI lets the user retry.
        }
    }

    private void StartMonitoring()
    {
        if (_monitor is not null) return;

        try
        {
            _monitor = new ClipboardMonitor();
            _monitor.ClipboardChanged += OnClipboardChanged;
            _toggleItem.Text = "Pause monitoring";
            _toggleItem.Checked = true;
            UpdateTooltip();
        }
        catch (Exception ex)
        {
            _toggleItem.Text = "Resume monitoring";
            _toggleItem.Checked = false;
            UpdateTooltip();
            ShowError($"Could not start clipboard monitoring: {ex.Message}");
        }
    }

    private void StopMonitoring()
    {
        if (_monitor is null) return;
        _monitor.ClipboardChanged -= OnClipboardChanged;
        _monitor.Dispose();
        _monitor = null;
        _toggleItem.Text = "Resume monitoring";
        _toggleItem.Checked = false;
        UpdateTooltip();
    }

    private void OnClipboardChanged(object? sender, EventArgs e)
    {
        _handler.HandleClipboardChange();
    }

    private void OnToggleMonitoring(object? sender, EventArgs e)
    {
        _settings.MonitoringEnabled = !_settings.MonitoringEnabled;
        SafeSaveSettings();

        if (_settings.MonitoringEnabled) StartMonitoring();
        else StopMonitoring();
    }

    private void OnOpenFolder(object? sender, EventArgs e)
    {
        try
        {
            var folder = string.IsNullOrWhiteSpace(_settings.SaveFolder)
                ? AppSettings.DefaultSaveFolder()
                : _settings.SaveFolder;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            ShowError($"Could not open folder: {ex.Message}");
        }
    }

    private void OnOpenSettings(object? sender, EventArgs e)
    {
        if (_settingsForm is { IsDisposed: false })
        {
            _settingsForm.WindowState = FormWindowState.Normal;
            _settingsForm.Activate();
            return;
        }

        _settingsForm = new SettingsForm(_settings);
        _settingsForm.SettingsApplied += OnSettingsApplied;
        _settingsForm.FormClosed += (_, _) => _settingsForm = null;
        _settingsForm.Show();
        _settingsForm.Activate();
    }

    private void OnSettingsApplied(object? sender, EventArgs e)
    {
        // Reconcile monitoring state with newly-applied preferences.
        if (_settings.MonitoringEnabled && _monitor is null) StartMonitoring();
        else if (!_settings.MonitoringEnabled && _monitor is not null) StopMonitoring();
    }

    private void OnImageSaved(object? sender, ImageSavedEventArgs e)
    {
        // Marshal back to the UI thread — handler raises this from a Task.Run.
        _uiContext.Post(_ =>
        {
            UpdateTooltip();

            if (!_settings.ShowSaveNotifications) return;

            try
            {
                _trayIcon.BalloonTipTitle = "Clippped";
                _trayIcon.BalloonTipText = $"Saved {Path.GetFileName(e.FilePath)}";
                _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
                _trayIcon.ShowBalloonTip(2000);
            }
            catch
            {
                // Notifications are best-effort.
            }
        }, null);
    }

    private void UpdateTooltip()
    {
        // NotifyIcon.Text is capped at 127 chars on legacy paths — keep terse.
        var status = _monitor is not null ? "monitoring" : "paused";
        var tip = _handler.TotalSaved switch
        {
            0 => $"Clippped — {status}",
            1 => $"Clippped — {status} · 1 image saved",
            _ => $"Clippped — {status} · {_handler.TotalSaved} images saved",
        };
        if (tip.Length > 127) tip = tip.Substring(0, 127);
        try { _trayIcon.Text = tip; } catch { }
    }

    private void OnError(object? sender, string message)
    {
        _uiContext.Post(_ =>
        {
            try
            {
                _trayIcon.BalloonTipTitle = "Clippped";
                _trayIcon.BalloonTipText = message;
                _trayIcon.BalloonTipIcon = ToolTipIcon.Warning;
                _trayIcon.ShowBalloonTip(3000);
            }
            catch { }
        }, null);
    }

    private void ShowError(string message)
    {
        MessageBox.Show(message, "Clippped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void SafeSaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { ShowError($"Could not save settings: {ex.Message}"); }
    }

    private void OnOpenLastImage(object? sender, EventArgs e)
    {
        var path = _handler.LastSavedPath;
        if (path is null || !File.Exists(path))
        {
            ShowError("No image has been saved yet in this session.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError($"Could not open file: {ex.Message}");
        }
    }

    private void OnExit(object? sender, EventArgs e)
    {
        ExitThread();
    }

    private static Icon LoadTrayIcon()
    {
        // Application.ExecutablePath is the WinForms-friendly equivalent of
        // .NET 6+ Environment.ProcessPath, available on .NET Framework 4.8.
        var exePath = Application.ExecutablePath;

        // 1) Sibling app.ico (preferred — multi-resolution, gives Windows the
        //    crispest tray rendering at every DPI).
        try
        {
            var exeDir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrEmpty(exeDir))
            {
                var ico = Path.Combine(exeDir, "app.ico");
                if (File.Exists(ico)) return new Icon(ico);
            }
        }
        catch { }

        // 2) Icon embedded in the EXE resource (fallback if the .ico isn't a
        //    loose file — e.g. single-file publish layouts).
        try
        {
            if (!string.IsNullOrEmpty(exePath))
            {
                var extracted = Icon.ExtractAssociatedIcon(exePath);
                if (extracted is not null) return extracted;
            }
        }
        catch { }

        // 3) Last-resort stock icon so the tray entry always renders.
        return SystemIcons.Application;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopMonitoring();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _settingsForm?.Dispose();
        }
        base.Dispose(disposing);
    }
}
