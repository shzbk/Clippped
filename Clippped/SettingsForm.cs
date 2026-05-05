using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Clippped;

/// <summary>
/// Tabbed settings dialog. Three sections: General (folder + behaviour),
/// File (output format + naming), About (version + links).
/// </summary>
internal sealed class SettingsForm : Form
{
    private readonly AppSettings _settings;

    // General
    private TextBox _folderBox = null!;
    private CheckBox _monitoringCheck = null!;
    private CheckBox _startupCheck = null!;
    private CheckBox _notifyCheck = null!;
    private CheckBox _soundCheck = null!;

    // File
    private ComboBox _formatCombo = null!;
    private TrackBar _qualityBar = null!;
    private Label _qualityValueLabel = null!;
    private Label _qualityLabel = null!;
    private Label _filenameInfoLabel = null!;

    // Footer
    private Button _okButton = null!;
    private Button _cancelButton = null!;

    public event EventHandler? SettingsApplied;

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;

        Text = "Clippped — Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        ClientSize = new Size(560, 460);
        Font = new Font("Segoe UI", 9.25f);
        Icon = LoadAppIcon();
        BackColor = Color.FromArgb(248, 249, 251);

        BuildLayout();
        LoadValues();
    }

    private void BuildLayout()
    {
        var tabs = new TabControl
        {
            Location = new Point(12, 12),
            Size = new Size(536, 396),
            Padding = new Point(14, 6),
        };

        tabs.TabPages.Add(BuildGeneralTab());
        tabs.TabPages.Add(BuildFilesTab());
        tabs.TabPages.Add(BuildAboutTab());

        _okButton = new Button
        {
            Text = "Save",
            DialogResult = DialogResult.OK,
            Location = new Point(360, 420),
            Size = new Size(92, 30),
            BackColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
        };
        _okButton.FlatAppearance.BorderSize = 0;
        _okButton.Click += OnSave;

        _cancelButton = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            Location = new Point(458, 420),
            Size = new Size(90, 30),
            FlatStyle = FlatStyle.Flat,
        };
        _cancelButton.FlatAppearance.BorderColor = Color.FromArgb(209, 213, 219);
        _cancelButton.Click += (_, _) => Close();

        Controls.Add(tabs);
        Controls.Add(_okButton);
        Controls.Add(_cancelButton);

        AcceptButton = _okButton;
        CancelButton = _cancelButton;
    }

    // ---------- Tab: General ----------
    private TabPage BuildGeneralTab()
    {
        var page = new TabPage("General") { BackColor = Color.White, Padding = new Padding(16) };

        var folderHeader = SectionLabel("Save location", new Point(16, 16));
        var folderHelp = HelpLabel("Where new images are written.", new Point(16, 38));

        _folderBox = new TextBox
        {
            Location = new Point(16, 60),
            Size = new Size(380, 26),
        };

        var browseBtn = SecondaryButton("Browse…", new Point(404, 59));
        browseBtn.Click += OnBrowse;

        var resetBtn = LinkButton("Reset to default", new Point(16, 92));
        resetBtn.Click += (_, _) => _folderBox.Text = AppSettings.DefaultSaveFolder();

        // Behaviour section
        var behaviourHeader = SectionLabel("Behaviour", new Point(16, 140));

        _monitoringCheck = new CheckBox
        {
            Text = "Enable clipboard monitoring",
            AutoSize = true,
            Location = new Point(16, 168),
        };

        _startupCheck = new CheckBox
        {
            Text = "Run automatically when Windows starts",
            AutoSize = true,
            Location = new Point(16, 196),
        };

        _notifyCheck = new CheckBox
        {
            Text = "Show a tray notification when an image is saved",
            AutoSize = true,
            Location = new Point(16, 224),
        };

        _soundCheck = new CheckBox
        {
            Text = "Play a sound when an image is saved",
            AutoSize = true,
            Location = new Point(16, 252),
        };

        page.Controls.AddRange(new Control[]
        {
            folderHeader, folderHelp, _folderBox, browseBtn, resetBtn,
            behaviourHeader, _monitoringCheck, _startupCheck, _notifyCheck, _soundCheck,
        });

        return page;
    }

    // ---------- Tab: Files ----------
    private TabPage BuildFilesTab()
    {
        var page = new TabPage("Files") { BackColor = Color.White, Padding = new Padding(16) };

        var fmtHeader = SectionLabel("Output format", new Point(16, 16));
        var fmtHelp = HelpLabel("PNG preserves quality and transparency. JPG produces smaller files.", new Point(16, 38));

        _formatCombo = new ComboBox
        {
            Location = new Point(16, 64),
            Size = new Size(160, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
        };
        _formatCombo.Items.Add("PNG (lossless)");
        _formatCombo.Items.Add("JPG (smaller)");
        _formatCombo.SelectedIndexChanged += (_, _) => UpdateQualityVisibility();

        _qualityLabel = new Label
        {
            Text = "JPG quality",
            AutoSize = true,
            Location = new Point(196, 67),
        };

        _qualityBar = new TrackBar
        {
            Location = new Point(280, 60),
            Size = new Size(180, 40),
            Minimum = 10,
            Maximum = 100,
            TickFrequency = 10,
            SmallChange = 5,
            LargeChange = 10,
        };
        _qualityBar.ValueChanged += (_, _) => _qualityValueLabel.Text = _qualityBar.Value.ToString();

        _qualityValueLabel = new Label
        {
            Text = "90",
            AutoSize = true,
            Location = new Point(466, 67),
            ForeColor = Color.FromArgb(75, 85, 99),
        };

        var nameHeader = SectionLabel("File names", new Point(16, 124));
        _filenameInfoLabel = new Label
        {
            Location = new Point(16, 150),
            Size = new Size(484, 44),
            ForeColor = Color.FromArgb(75, 85, 99),
            Text = "Files are named with the date and time they were saved\n(for example, 2026-05-05_14-32-08.png).",
        };

        page.Controls.AddRange(new Control[]
        {
            fmtHeader, fmtHelp, _formatCombo,
            _qualityLabel, _qualityBar, _qualityValueLabel,
            nameHeader, _filenameInfoLabel,
        });

        return page;
    }

    // ---------- Tab: About ----------
    private TabPage BuildAboutTab()
    {
        var page = new TabPage("About") { BackColor = Color.White, Padding = new Padding(16) };

        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        var iconBox = new PictureBox
        {
            Image = LoadAppIcon().ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Location = new Point(16, 16),
            Size = new Size(64, 64),
        };

        var titleLabel = new Label
        {
            Text = "Clippped",
            AutoSize = true,
            Location = new Point(96, 16),
            Font = new Font("Segoe UI Semibold", 16f),
            ForeColor = Color.FromArgb(17, 24, 39),
        };

        var versionLabel = new Label
        {
            Text = $"Version {version}",
            AutoSize = true,
            Location = new Point(96, 52),
            ForeColor = Color.FromArgb(75, 85, 99),
        };

        var taglineLabel = new Label
        {
            Text = "A passive, read-only Windows utility that auto-saves clipboard images.",
            AutoSize = true,
            Location = new Point(16, 100),
            Size = new Size(484, 22),
        };

        var configPathLabel = new Label
        {
            Text = $"Config:  {AppSettings.ConfigFilePath}",
            Location = new Point(16, 140),
            Size = new Size(484, 22),
            AutoEllipsis = true,
            ForeColor = Color.FromArgb(75, 85, 99),
        };

        var saveFolderLabel = new Label
        {
            Text = $"Default folder:  {AppSettings.DefaultSaveFolder()}",
            Location = new Point(16, 164),
            Size = new Size(484, 22),
            AutoEllipsis = true,
            ForeColor = Color.FromArgb(75, 85, 99),
        };

        var copyrightLabel = new Label
        {
            Text = $"© {DateTime.Now.Year} Clippped — MIT licensed.",
            AutoSize = true,
            Location = new Point(16, 320),
            ForeColor = Color.FromArgb(107, 114, 128),
        };

        page.Controls.AddRange(new Control[]
        {
            iconBox, titleLabel, versionLabel,
            taglineLabel, configPathLabel, saveFolderLabel, copyrightLabel,
        });

        return page;
    }

    // ---------- Layout helpers ----------
    private static Label SectionLabel(string text, Point loc) => new()
    {
        Text = text,
        AutoSize = true,
        Location = loc,
        Font = new Font("Segoe UI Semibold", 10.5f),
        ForeColor = Color.FromArgb(17, 24, 39),
    };

    private static Label HelpLabel(string text, Point loc) => new()
    {
        Text = text,
        AutoSize = true,
        Location = loc,
        ForeColor = Color.FromArgb(107, 114, 128),
        MaximumSize = new Size(484, 0),
    };

    private static Button SecondaryButton(string text, Point loc)
    {
        var b = new Button
        {
            Text = text,
            Location = loc,
            Size = new Size(96, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(31, 41, 55),
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(209, 213, 219);
        return b;
    }

    private static Button LinkButton(string text, Point loc)
    {
        var b = new Button
        {
            Text = text,
            Location = loc,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = Color.FromArgb(37, 99, 235),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(0, 4, 0, 4),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = Color.Transparent;
        return b;
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var dir = Path.GetDirectoryName(Application.ExecutablePath);
            if (!string.IsNullOrEmpty(dir))
            {
                var p = Path.Combine(dir, "app.ico");
                if (File.Exists(p)) return new Icon(p);
            }
        }
        catch { }
        return SystemIcons.Application;
    }

    // ---------- Values <-> UI ----------
    private void LoadValues()
    {
        _folderBox.Text = _settings.SaveFolder;
        _monitoringCheck.Checked = _settings.MonitoringEnabled;
        _startupCheck.Checked = _settings.RunOnStartup;
        _notifyCheck.Checked = _settings.ShowSaveNotifications;
        _soundCheck.Checked = _settings.PlaySoundOnSave;

        _formatCombo.SelectedIndex = _settings.ImageFormat == ImageOutputFormat.Jpeg ? 1 : 0;
        _qualityBar.Value = Math.Max(10, Math.Min(100, _settings.JpegQuality));
        _qualityValueLabel.Text = _qualityBar.Value.ToString();
        UpdateQualityVisibility();
    }

    private void UpdateQualityVisibility()
    {
        var jpg = _formatCombo.SelectedIndex == 1;
        _qualityLabel.Visible = jpg;
        _qualityBar.Visible = jpg;
        _qualityValueLabel.Visible = jpg;
    }

    private void OnBrowse(object? sender, EventArgs e)
    {
        // .NET Framework 4.8's FolderBrowserDialog lacks UseDescriptionForTitle
        // and InitialDirectory — both are .NET Core 3.0+ additions. Workaround
        // for InitialDirectory: assign SelectedPath, which the dialog uses as
        // the starting selection when shown.
        using var dlg = new FolderBrowserDialog
        {
            Description = "Choose where Clippped saves clipboard images",
            ShowNewFolderButton = true,
            SelectedPath = Directory.Exists(_folderBox.Text)
                ? _folderBox.Text
                : AppSettings.DefaultSaveFolder(),
        };
        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            _folderBox.Text = dlg.SelectedPath;
        }
    }

    private void OnSave(object? sender, EventArgs e)
    {
        var folder = (_folderBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(folder)) folder = AppSettings.DefaultSaveFolder();

        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not create folder:\n{ex.Message}",
                "Clippped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        _settings.SaveFolder = folder;
        _settings.MonitoringEnabled = _monitoringCheck.Checked;
        _settings.ShowSaveNotifications = _notifyCheck.Checked;
        _settings.PlaySoundOnSave = _soundCheck.Checked;
        _settings.ImageFormat = _formatCombo.SelectedIndex == 1 ? ImageOutputFormat.Jpeg : ImageOutputFormat.Png;
        _settings.JpegQuality = _qualityBar.Value;
        // Filename template is locked to the default — no UI for it.
        _settings.FilenameTemplate = "{datetime}";

        // Apply Run-on-Startup change to the registry only when it changed.
        if (_settings.RunOnStartup != _startupCheck.Checked)
        {
            try
            {
                StartupManager.SetEnabled(_startupCheck.Checked);
                _settings.RunOnStartup = _startupCheck.Checked;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not update Windows startup setting:\n{ex.Message}",
                    "Clippped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _startupCheck.Checked = _settings.RunOnStartup;
                DialogResult = DialogResult.None;
                return;
            }
        }

        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save settings file:\n{ex.Message}",
                "Clippped", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            DialogResult = DialogResult.None;
            return;
        }

        SettingsApplied?.Invoke(this, EventArgs.Empty);
        Close();
    }
}
