using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Clippped;

/// <summary>
/// Reads images from the clipboard and writes them to disk.
///
/// READ-ONLY contract: this class never calls Clipboard.SetData / Clear /
/// SetImage. It only inspects the clipboard. Non-image formats (text, files,
/// HTML, etc.) are ignored entirely — we never even read their bytes.
///
/// Dedup: a SHA-256 of the saved image bytes is held in memory so the same
/// image being placed on the clipboard repeatedly only writes one file.
/// </summary>
internal sealed class ClipboardImageHandler
{
    private readonly AppSettings _settings;
    private readonly object _gate = new();
    private string? _lastImageHash;
    private DateTime _lastSaveUtc = DateTime.MinValue;
    private DateTime _seqDate = DateTime.MinValue.Date;
    private int _seqCounter;

    // Tiny debounce window — Windows occasionally fires WM_CLIPBOARDUPDATE
    // multiple times in rapid succession for a single user action.
    private static readonly TimeSpan DebounceWindow = TimeSpan.FromMilliseconds(250);

    public event EventHandler<ImageSavedEventArgs>? ImageSaved;
    public event EventHandler<string>? Error;

    public int TotalSaved { get; private set; }
    public DateTime? LastSavedAt { get; private set; }
    public string? LastSavedPath { get; private set; }

    public ClipboardImageHandler(AppSettings settings)
    {
        _settings = settings;
    }

    /// <summary>
    /// Entry point invoked from the clipboard-change UI thread. Off-loads
    /// disk I/O to a background task so the message pump isn't blocked.
    /// </summary>
    public void HandleClipboardChange()
    {
        // Quick check on UI thread — clipboard APIs require STA, so we must
        // read here. We extract the encoded image bytes, then hand off.
        ImagePayload? payload = null;
        try
        {
            payload = TryExtractImage();
        }
        catch (Exception ex)
        {
            // Clipboard can transiently fail if another process has it open.
            // Don't surface to the user — just skip this update.
            System.Diagnostics.Debug.WriteLine($"Clipboard read failed: {ex.Message}");
            return;
        }

        if (payload is null) return;

        _ = Task.Run(() => SaveAsync(payload));
    }

    /// <summary>
    /// Inspects the clipboard for image data. Returns the raw image bits
    /// (already-encoded PNG bytes, or a Bitmap to be re-encoded), or null
    /// if the clipboard does not contain an image we should save.
    ///
    /// Format priority:
    ///   1. "PNG" — Snipping Tool / Win+Shift+S provides this with alpha intact.
    ///      Read via Win32 directly (Clipboard.GetData("PNG") in .NET 8 returns
    ///      a zero-filled buffer for non-standard formats).
    ///   2. CF_DIB / CF_BITMAP — generic bitmap; we keep the Bitmap and let
    ///      the encoder write the user-chosen format (PNG/JPG).
    /// </summary>
    private static ImagePayload? TryExtractImage()
    {
        const int maxAttempts = 4;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            try
            {
                var pngBytes = Win32ClipboardReader.ReadFormatBytes("PNG");
                if (pngBytes is { Length: > 8 } && IsPngSignature(pngBytes))
                {
                    return ImagePayload.FromPng(pngBytes);
                }

                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage();
                    if (img is null) return null;
                    return ImagePayload.FromBitmap(img);
                }

                return null;
            }
            catch (ExternalException)
            {
                Thread.Sleep(50 * (attempt + 1));
            }
        }

        return null;
    }

    private static bool IsPngSignature(byte[] b) =>
        b.Length >= 8 &&
        b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 &&
        b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A;

    private void SaveAsync(ImagePayload payload)
    {
        try
        {
            var bytes = EncodeImage(payload, _settings.ImageFormat, _settings.JpegQuality);
            payload.Dispose();

            var hash = ComputeHash(bytes);

            lock (_gate)
            {
                var now = DateTime.UtcNow;

                // Hash dedup: identical content → skip.
                if (_lastImageHash == hash) return;

                // Time debounce: Windows sometimes fires the listener twice
                // for one user action; reject anything within the window.
                if ((now - _lastSaveUtc) < DebounceWindow) return;

                _lastImageHash = hash;
                _lastSaveUtc = now;
            }

            var when = DateTime.Now;
            var folder = ResolveSaveFolder(when);
            Directory.CreateDirectory(folder);

            var ext = _settings.ImageFormat == ImageOutputFormat.Jpeg ? ".jpg" : ".png";
            var fileName = BuildFileName(folder, when, ext);
            File.WriteAllBytes(fileName, bytes);

            TotalSaved++;
            LastSavedAt = when;
            LastSavedPath = fileName;

            if (_settings.PlaySoundOnSave)
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }

            ImageSaved?.Invoke(this, new ImageSavedEventArgs(fileName));
        }
        catch (Exception ex)
        {
            Error?.Invoke(this, $"Failed to save clipboard image: {ex.Message}");
        }
    }

    private string ResolveSaveFolder(DateTime when)
    {
        var root = string.IsNullOrWhiteSpace(_settings.SaveFolder)
            ? AppSettings.DefaultSaveFolder()
            : _settings.SaveFolder;
        return _settings.DailySubfolder
            ? Path.Combine(root, when.ToString("yyyy-MM-dd"))
            : root;
    }

    private string BuildFileName(string folder, DateTime when, string extension)
    {
        var baseName = RenderTemplate(_settings.FilenameTemplate, when);
        baseName = SanitizeFileName(baseName);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = when.ToString("yyyy-MM-dd_HH-mm-ss");

        var path = Path.Combine(folder, baseName + extension);
        if (!File.Exists(path)) return path;

        // Collision: try _2, _3, … then a guid as last resort.
        for (var i = 2; i < 1000; i++)
        {
            var alt = Path.Combine(folder, $"{baseName}_{i}{extension}");
            if (!File.Exists(alt)) return alt;
        }
        return Path.Combine(folder, $"{baseName}_{Guid.NewGuid():N}{extension}");
    }

    private string RenderTemplate(string template, DateTime when)
    {
        // Per-day sequence counter; resets at midnight.
        var today = when.Date;
        if (today != _seqDate)
        {
            _seqDate = today;
            _seqCounter = 0;
        }
        _seqCounter++;

        return template
            .Replace("{datetime}", when.ToString("yyyy-MM-dd_HH-mm-ss"))
            .Replace("{date}", when.ToString("yyyy-MM-dd"))
            .Replace("{time}", when.ToString("HH-mm-ss"))
            .Replace("{timestamp}", new DateTimeOffset(when).ToUnixTimeSeconds().ToString())
            .Replace("{n}", _seqCounter.ToString("D4"));
    }

    private static string SanitizeFileName(string s)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var chars = s.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars).Trim();
    }

    private static byte[] EncodeImage(ImagePayload payload, ImageOutputFormat format, int jpegQuality)
    {
        // PNG passthrough: we already have valid PNG bytes from the clipboard.
        if (payload.PngBytes is not null && format == ImageOutputFormat.Png)
        {
            return payload.PngBytes;
        }

        // Otherwise re-encode through System.Drawing.
        using var ms = new MemoryStream();
        if (format == ImageOutputFormat.Jpeg)
        {
            var jpegEncoder = ImageCodecInfo.GetImageEncoders()
                .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            if (jpegEncoder is null)
            {
                payload.GetBitmap().Save(ms, ImageFormat.Jpeg);
            }
            else
            {
                var qParam = new EncoderParameter(Encoder.Quality, (long)jpegQuality);
                var ep = new EncoderParameters(1) { Param = { [0] = qParam } };
                payload.GetBitmap().Save(ms, jpegEncoder, ep);
            }
        }
        else
        {
            payload.GetBitmap().Save(ms, ImageFormat.Png);
        }
        return ms.ToArray();
    }

    private static string ComputeHash(byte[] data)
    {
        // .NET Framework 4.8 lacks SHA256.HashData / Convert.ToHexString
        // (both are .NET 5+). Use the instance API and BitConverter instead.
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(data);
        return BitConverter.ToString(hash).Replace("-", "");
    }

    /// <summary>
    /// Holds either pre-encoded PNG bytes (from Snipping Tool's "PNG"
    /// clipboard format) or a decoded Bitmap (from CF_DIB/CF_BITMAP). The
    /// encoder picks the cheapest path.
    /// </summary>
    private sealed class ImagePayload : IDisposable
    {
        public byte[]? PngBytes { get; private set; }
        private Image? _bitmap;

        public static ImagePayload FromPng(byte[] bytes) => new() { PngBytes = bytes };
        public static ImagePayload FromBitmap(Image bmp) => new() { _bitmap = bmp };

        public Image GetBitmap()
        {
            if (_bitmap is not null) return _bitmap;
            if (PngBytes is not null)
            {
                using var ms = new MemoryStream(PngBytes);
                _bitmap = Image.FromStream(ms);
                return _bitmap;
            }
            throw new InvalidOperationException("Empty payload.");
        }

        public void Dispose() => _bitmap?.Dispose();
    }
}

internal sealed class ImageSavedEventArgs : EventArgs
{
    public string FilePath { get; }
    public ImageSavedEventArgs(string filePath) => FilePath = filePath;
}
