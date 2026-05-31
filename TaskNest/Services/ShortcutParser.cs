using System;
using System.IO;

namespace InPro.Services;

public class ShortcutParser
{
    public static (string? target, string? args, string? workingDir) Resolve(string lnkPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(lnkPath)) return (null, null, null);
            if (!File.Exists(lnkPath)) return (null, null, null);
            if (!lnkPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                return (null, null, null);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return (null, null, null);

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(lnkPath);

            string? target = shortcut.TargetPath;
            string? args = shortcut.Arguments;
            string? workingDir = shortcut.WorkingDirectory;

            // Release COM object
            System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
            System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);

            if (string.IsNullOrWhiteSpace(target)) return (null, null, null);
            if (!File.Exists(target) && !Directory.Exists(target))
            {
                // Try resolving relative path
                var dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    var combined = Path.Combine(dir, target);
                    if (File.Exists(combined)) target = combined;
                }
            }

            return (target, args, workingDir);
        }
        catch
        {
            return (null, null, null);
        }
    }
}
