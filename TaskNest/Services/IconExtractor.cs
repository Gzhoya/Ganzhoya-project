using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace InPro.Services;

public class IconExtractor
{
    private static readonly string CacheDir = File.Exists(Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath)!, ".portable"))
        ? Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "Icons")
        : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "Icons");

    private static readonly string Shell32Path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System), "shell32.dll");

    /// <summary>
    /// Extracts icon from an exe/lnk file and returns the cached PNG file path.
    /// Returns null if extraction fails (UI should show default icon).
    /// Never throws.
    /// </summary>
    public static string? ExtractAndCache(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return null;

        try
        {
            // Resolve .lnk to actual target first
            var target = filePath;
            if (filePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var resolved = ShortcutParser.Resolve(filePath);
                    if (!string.IsNullOrWhiteSpace(resolved.target))
                        target = resolved.target;
                }
                catch
                {
                    // Keep original path
                }
            }

            // Check if target exists
            if (!File.Exists(target) && !Directory.Exists(target))
            {
                // Try resolving bare exe name
                var resolved = ResolveExePath(target);
                if (resolved != null) target = resolved;
                else return GetDefaultIconPath();
            }

            var cacheKey = target.ToLowerInvariant();
            var cacheFile = GetCachePath(cacheKey);

            if (File.Exists(cacheFile)) return cacheFile;

            Directory.CreateDirectory(CacheDir);

            using var icon = Icon.ExtractAssociatedIcon(target);
            if (icon == null) return GetDefaultIconPath();

            using var bmp = icon.ToBitmap();
            bmp.Save(cacheFile, ImageFormat.Png);
            return cacheFile;
        }
        catch
        {
            return GetDefaultIconPath();
        }
    }

    private static string? GetDefaultIconPath()
    {
        try
        {
            if (!File.Exists(Shell32Path)) return null;
            var cacheFile = GetCachePath(Shell32Path.ToLowerInvariant());
            if (File.Exists(cacheFile)) return cacheFile;

            Directory.CreateDirectory(CacheDir);
            using var icon = Icon.ExtractAssociatedIcon(Shell32Path);
            if (icon == null) return null;
            using var bmp = icon.ToBitmap();
            bmp.Save(cacheFile, ImageFormat.Png);
            return cacheFile;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveExePath(string name)
    {
        try
        {
            var sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var full = Path.Combine(sysDir, name);
            if (File.Exists(full)) return full;

            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                full = Path.Combine(sysDir, name + ".exe");
                if (File.Exists(full)) return full;
            }

            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(dir)) continue;
                try
                {
                    full = Path.Combine(dir.Trim(), name);
                    if (File.Exists(full)) return full;
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        full = Path.Combine(dir.Trim(), name + ".exe");
                        if (File.Exists(full)) return full;
                    }
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private static string GetCachePath(string key)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(key));
        var sb = new StringBuilder();
        foreach (var b in hash) sb.Append(b.ToString("x2"));
        return Path.Combine(CacheDir, sb.ToString() + ".png");
    }

    /// <summary>
    /// Converts a cached icon file path to a WPF BitmapImage.
    /// Never throws.
    /// </summary>
    public static System.Windows.Media.ImageSource? LoadFromCache(string? cachePath)
    {
        if (string.IsNullOrWhiteSpace(cachePath)) return null;
        if (!File.Exists(cachePath)) return null;
        try
        {
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(cachePath);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
