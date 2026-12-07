using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aetherion.Setup;

internal sealed record SetupSettings(string? InstallDirectory)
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

    internal static void Save(string directory, string key)
    {
        Directory.CreateDirectory(SettingsDirectory);
        var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(KeyPath, encrypted);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new SetupSettings(directory)));
    }
}
