using System.Runtime.InteropServices;

namespace Aetherion.Setup;

internal static class ApplicationShortcuts
{
    internal static string StartMenuPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Windows", "Start Menu", "Programs", "Aetherion", "Aetherion.lnk");

    internal static string DesktopPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Aetherion.lnk");

    internal static bool Create(string gameExecutable, string shortcutPath)
    {
        gameExecutable = Path.GetFullPath(gameExecutable);
        shortcutPath = Path.GetFullPath(shortcutPath);
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        object shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("Could not start Windows Script Host.");
        object? shortcut = null;
        try
        {
            dynamic automation = shell;
            shortcut = automation.CreateShortcut(shortcutPath);
            dynamic link = shortcut;
            if (File.Exists(shortcutPath))
            {
                var existingTarget = Path.GetFullPath((string)link.TargetPath);
                if (!string.Equals(existingTarget, gameExecutable, StringComparison.OrdinalIgnoreCase))
                    throw new IOException($"A different shortcut already exists at {shortcutPath}.");
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
            link.TargetPath = gameExecutable;
            link.WorkingDirectory = Path.GetDirectoryName(gameExecutable)!;
            link.Description = "Aetherion";
            link.IconLocation = $"{gameExecutable},0";
            link.Save();
            return true;
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut))
                Marshal.FinalReleaseComObject(shortcut);
            if (Marshal.IsComObject(shell))
                Marshal.FinalReleaseComObject(shell);
        }
    }

    internal static bool RemoveIfTarget(string shortcutPath, string gameExecutable)
    {
        if (!File.Exists(shortcutPath))
            return false;

        var target = GetTarget(shortcutPath);
        if (!string.Equals(target, Path.GetFullPath(gameExecutable), StringComparison.OrdinalIgnoreCase))
            return false;

        File.Delete(shortcutPath);
        var parent = Path.GetDirectoryName(shortcutPath)!;
        if (string.Equals(Path.GetFileName(parent), "Aetherion", StringComparison.OrdinalIgnoreCase) &&
            Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
            Directory.Delete(parent);
        return true;
    }

    internal static string GetTarget(string shortcutPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        object shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("Could not start Windows Script Host.");
        object? shortcut = null;
        try
        {
            dynamic automation = shell;
            shortcut = automation.CreateShortcut(Path.GetFullPath(shortcutPath));
            dynamic link = shortcut;
            var target = (string)link.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? string.Empty : Path.GetFullPath(target);
        }
        finally
        {
            if (shortcut is not null && Marshal.IsComObject(shortcut))
                Marshal.FinalReleaseComObject(shortcut);
            if (Marshal.IsComObject(shell))
                Marshal.FinalReleaseComObject(shell);
        }
    }
}
