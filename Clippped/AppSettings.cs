using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Clippped;

public enum ImageOutputFormat
{
    Png = 0,
    Jpeg = 1,
}

/// <summary>
/// Application settings, persisted as JSON at %APPDATA%\Clippped\settings.json.
///
/// JSON serialization is hand-rolled (≈70 lines) to avoid pulling in the
/// System.Text.Json NuGet package on .NET Framework 4.8 — keeps the
/// distributable down to a single EXE with zero NuGet dependencies.
///
/// The file format is forwards-compatible: unknown keys are ignored on read,
/// missing keys fall back to defaults. Add new fields freely.
/// </summary>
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
    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clippped");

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
                var loaded = Deserialize(json);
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
        File.WriteAllText(ConfigFilePath, Serialize(this));
    }

    private void Normalize()
    {
        if (string.IsNullOrWhiteSpace(SaveFolder)) SaveFolder = DefaultSaveFolder();
        if (string.IsNullOrWhiteSpace(FilenameTemplate)) FilenameTemplate = "{datetime}";
        if (JpegQuality < 1) JpegQuality = 1;
        if (JpegQuality > 100) JpegQuality = 100;
    }

    // ----------------------------------------------------------------
    // Hand-rolled JSON: just what we need for our flat settings object.
    // Schema is fixed (no nested objects, no arrays), so we don't need a
    // generic parser. Keeps the EXE dependency-free on net48.
    // ----------------------------------------------------------------

    private static string Serialize(AppSettings s)
    {
        var sb = new StringBuilder(256);
        sb.AppendLine("{");
        WriteString(sb, "saveFolder", s.SaveFolder, last: false);
        WriteBool  (sb, "dailySubfolder", s.DailySubfolder, last: false);
        WriteBool  (sb, "monitoringEnabled", s.MonitoringEnabled, last: false);
        WriteBool  (sb, "runOnStartup", s.RunOnStartup, last: false);
        WriteBool  (sb, "showSaveNotifications", s.ShowSaveNotifications, last: false);
        WriteBool  (sb, "playSoundOnSave", s.PlaySoundOnSave, last: false);
        WriteString(sb, "imageFormat", s.ImageFormat == ImageOutputFormat.Jpeg ? "jpeg" : "png", last: false);
        WriteInt   (sb, "jpegQuality", s.JpegQuality, last: false);
        WriteString(sb, "filenameTemplate", s.FilenameTemplate, last: true);
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void WriteString(StringBuilder sb, string key, string value, bool last)
    {
        sb.Append("  \"").Append(key).Append("\": \"").Append(EscapeJson(value)).Append('"');
        if (!last) sb.Append(',');
        sb.AppendLine();
    }
    private static void WriteBool(StringBuilder sb, string key, bool value, bool last)
    {
        sb.Append("  \"").Append(key).Append("\": ").Append(value ? "true" : "false");
        if (!last) sb.Append(',');
        sb.AppendLine();
    }
    private static void WriteInt(StringBuilder sb, string key, int value, bool last)
    {
        sb.Append("  \"").Append(key).Append("\": ").Append(value.ToString(CultureInfo.InvariantCulture));
        if (!last) sb.Append(',');
        sb.AppendLine();
    }

    private static string EscapeJson(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    private static AppSettings? Deserialize(string json)
    {
        var pairs = ParseFlatObject(json);
        if (pairs is null) return null;

        var s = new AppSettings();
        if (pairs.TryGetValue("saveFolder", out var v) && v.IsString)              s.SaveFolder = v.StringValue!;
        if (pairs.TryGetValue("dailySubfolder", out v) && v.IsBool)                s.DailySubfolder = v.BoolValue;
        if (pairs.TryGetValue("monitoringEnabled", out v) && v.IsBool)             s.MonitoringEnabled = v.BoolValue;
        if (pairs.TryGetValue("runOnStartup", out v) && v.IsBool)                  s.RunOnStartup = v.BoolValue;
        if (pairs.TryGetValue("showSaveNotifications", out v) && v.IsBool)         s.ShowSaveNotifications = v.BoolValue;
        if (pairs.TryGetValue("playSoundOnSave", out v) && v.IsBool)               s.PlaySoundOnSave = v.BoolValue;
        if (pairs.TryGetValue("imageFormat", out v) && v.IsString)
            s.ImageFormat = string.Equals(v.StringValue, "jpeg", StringComparison.OrdinalIgnoreCase)
                ? ImageOutputFormat.Jpeg : ImageOutputFormat.Png;
        if (pairs.TryGetValue("jpegQuality", out v) && v.IsNumber)                 s.JpegQuality = (int)v.NumberValue;
        if (pairs.TryGetValue("filenameTemplate", out v) && v.IsString)            s.FilenameTemplate = v.StringValue!;
        return s;
    }

    /// <summary>
    /// Tokenises a *flat* JSON object: { "key": "string" | true | false | 123 }.
    /// Doesn't support nested objects, arrays, escapes beyond the basics, or
    /// scientific notation — none of which our settings use.
    /// </summary>
    private static Dictionary<string, JsonValue>? ParseFlatObject(string json)
    {
        var dict = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
        var i = SkipWs(json, 0);
        if (i >= json.Length || json[i] != '{') return null;
        i++;

        while (true)
        {
            i = SkipWs(json, i);
            if (i >= json.Length) return null;
            if (json[i] == '}') return dict;

            // key
            if (json[i] != '"') return null;
            var key = ReadString(json, ref i);
            if (key is null) return null;

            i = SkipWs(json, i);
            if (i >= json.Length || json[i] != ':') return null;
            i++;
            i = SkipWs(json, i);
            if (i >= json.Length) return null;

            // value
            JsonValue val;
            var ch = json[i];
            if (ch == '"')
            {
                var s = ReadString(json, ref i);
                if (s is null) return null;
                val = JsonValue.OfString(s);
            }
            else if (ch == 't' || ch == 'f')
            {
                if (i + 4 <= json.Length && json.Substring(i, 4) == "true")  { val = JsonValue.OfBool(true);  i += 4; }
                else if (i + 5 <= json.Length && json.Substring(i, 5) == "false") { val = JsonValue.OfBool(false); i += 5; }
                else return null;
            }
            else if (ch == '-' || (ch >= '0' && ch <= '9'))
            {
                var start = i;
                if (ch == '-') i++;
                while (i < json.Length && (json[i] >= '0' && json[i] <= '9' || json[i] == '.')) i++;
                if (!double.TryParse(json.Substring(start, i - start),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return null;
                val = JsonValue.OfNumber(d);
            }
            else
            {
                return null;
            }

            dict[key] = val;

            i = SkipWs(json, i);
            if (i >= json.Length) return null;
            if (json[i] == ',') { i++; continue; }
            if (json[i] == '}') return dict;
            return null;
        }
    }

    private static int SkipWs(string s, int i)
    {
        while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        return i;
    }

    private static string? ReadString(string json, ref int i)
    {
        if (i >= json.Length || json[i] != '"') return null;
        i++;
        var sb = new StringBuilder();
        while (i < json.Length)
        {
            var c = json[i++];
            if (c == '"') return sb.ToString();
            if (c == '\\' && i < json.Length)
            {
                var esc = json[i++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > json.Length) return null;
                        if (!int.TryParse(json.Substring(i, 4), NumberStyles.HexNumber,
                                CultureInfo.InvariantCulture, out var code)) return null;
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default: return null;
                }
            }
            else
            {
                sb.Append(c);
            }
        }
        return null; // unterminated string
    }

    private struct JsonValue
    {
        public bool IsString, IsBool, IsNumber;
        public string? StringValue;
        public bool BoolValue;
        public double NumberValue;

        public static JsonValue OfString(string s) => new() { IsString = true, StringValue = s };
        public static JsonValue OfBool(bool b)    => new() { IsBool = true,   BoolValue = b };
        public static JsonValue OfNumber(double d) => new() { IsNumber = true, NumberValue = d };
    }
}
