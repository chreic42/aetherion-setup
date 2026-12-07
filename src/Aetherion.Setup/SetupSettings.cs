using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aetherion.Setup;

internal sealed record SetupSettings(
    string? InstallDirectory,
    bool? StartMenuShortcut = null,
    bool? DesktopShortcut = null,
    bool StartMenuShortcutOwned = false,
    bool DesktopShortcutOwned = false)
{
    private static readonly string SettingsDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AetherionSetup");
    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
    internal static readonly string KeyPath = Path.Combine(SettingsDirectory, "playtest.key");

    internal static SetupSettings Load()
    {
        if (!File.Exists(SettingsPath))
            return new SetupSettings(InstallDirectory: null);
        return JsonSerializer.Deserialize<SetupSettings>(File.ReadAllText(SettingsPath))
            ?? throw new InvalidDataException("Setup settings are invalid.");
    }

    internal static string LoadKey() =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyPath), null, DataProtectionScope.CurrentUser));

    internal static void Save(
        string directory,
        string key,
        bool startMenuShortcut,
        bool desktopShortcut,
        bool startMenuShortcutOwned,
        bool desktopShortcutOwned)
    {
        Directory.CreateDirectory(SettingsDirectory);
        var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(KeyPath, encrypted);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(
            new SetupSettings(directory, startMenuShortcut, desktopShortcut, startMenuShortcutOwned, desktopShortcutOwned)));
    }

    internal static void Remove(string directory)
    {
        var settings = Load();
        if (!string.Equals(settings.InstallDirectory, Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The saved setup settings belong to a different Aetherion installation.");
        if (File.Exists(KeyPath))
            File.Delete(KeyPath);
        if (File.Exists(SettingsPath))
            File.Delete(SettingsPath);
        if (Directory.Exists(SettingsDirectory) && !Directory.EnumerateFileSystemEntries(SettingsDirectory).Any())
            Directory.Delete(SettingsDirectory);
    }
}
