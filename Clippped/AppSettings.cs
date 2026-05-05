using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Clippped;

public enum ImageOutputFormat
{
    Png = 0,
    Jpeg = 1,
}

public sealed class AppSettings
{
    // --- Storage ---
    public string SaveFolder { get; set; } = DefaultSaveFolder();

    /// <summary>If true, saves go into a per-day subfolder (yyyy-MM-dd).</summary>
    public bool DailySubfolder { get; set; } = false;

    // --- Behaviour ---
    public bool MonitoringEnabled { get; set; } = true;
    public bool RunOnStartup { get; set; } = false;
    public bool ShowSaveNotifications { get; set; } = false;
    public bool PlaySoundOnSave { get; set; } = false;

    // --- Output ---
    public ImageOutputFormat ImageFormat { get; set; } = ImageOutputFormat.Png;

    /// <summary>JPEG quality (1–100). Ignored when ImageFormat is PNG.</summary>
    public int JpegQuality { get; set; } = 90;

    /// <summary>
    /// Filename template, supports tokens (case-sensitive):
    ///   {date}      → yyyy-MM-dd
    ///   {time}      → HH-mm-ss
    ///   {datetime}  → yyyy-MM-dd_HH-mm-ss   (default)
    ///   {timestamp} → unix epoch seconds
    ///   {n}         → 4-digit sequence number for the day
    /// Extension is appended automatically based on ImageFormat.
    /// </summary>
    public string FilenameTemplate { get; set; } = "{datetime}";

    // --- Paths ---
    [JsonIgnore]
    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clippped");

    [JsonIgnore]
    public static string ConfigFilePath => Path.Combine(ConfigDirectory, "settings.json");

    public static string DefaultSaveFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ClipboardScreenshots");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(ConfigFilePath))
            {
                var json = File.ReadAllText(ConfigFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts);
                if (loaded is not null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // Corrupt config — fall back to defaults rather than crash on startup.
        }

        var defaults = new AppSettings();
        defaults.Save();
        return defaults;
    }

    public void Save()
    {
        Normalize();
        Directory.CreateDirectory(ConfigDirectory);
        var json = JsonSerializer.Serialize(this, JsonOpts);
        File.WriteAllText(ConfigFilePath, json);
    }

    private void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SaveFolder)) SaveFolder = DefaultSaveFolder();
        if (string.IsNullOrWhiteSpace(FilenameTemplate)) FilenameTemplate = "{datetime}";
        if (JpegQuality < 1) JpegQuality = 1;
        if (JpegQuality > 100) JpegQuality = 100;
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
