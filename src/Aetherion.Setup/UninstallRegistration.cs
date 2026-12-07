using Microsoft.Win32;

namespace Aetherion.Setup;

internal static class UninstallRegistration
{
    private const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Aetherion";

    internal static void Register(string directory, string registryPath = RegistryPath)
    {
        directory = Path.GetFullPath(directory);
        var setup = Path.Combine(directory, "Aetherion.Setup.exe");
        var game = Path.Combine(directory, "Aetherion.exe");
        using var entry = Registry.CurrentUser.CreateSubKey(registryPath, writable: true)
            ?? throw new InvalidOperationException("Could not register Aetherion for uninstall.");
        entry.SetValue("DisplayName", "Aetherion");
        entry.SetValue("DisplayIcon", game);
        entry.SetValue("InstallLocation", directory);
        entry.SetValue("UninstallString", $"\"{setup}\" --uninstall --install-dir \"{directory}\"");
        entry.SetValue("NoModify", 1, RegistryValueKind.DWord);
        entry.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    internal static void Remove(string directory, string registryPath = RegistryPath)
    {
        string? registeredDirectory;
        using (var entry = Registry.CurrentUser.OpenSubKey(registryPath))
        {
            if (entry is null)
                return;
            registeredDirectory = entry.GetValue("InstallLocation") as string;
        }
        if (!string.Equals(registeredDirectory, Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The uninstall registration belongs to a different Aetherion installation.");

        Registry.CurrentUser.DeleteSubKeyTree(registryPath);
    }
}
