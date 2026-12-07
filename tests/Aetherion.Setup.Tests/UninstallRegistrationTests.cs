using Aetherion.Setup;
using Microsoft.Win32;
using Xunit;

namespace Aetherion.Setup.Tests;

public sealed class UninstallRegistrationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"aetherion-uninstall-test-{Guid.NewGuid():N}");
    private readonly string registryPath = $@"Software\Aetherion.Setup.Tests-{Guid.NewGuid():N}";

    [Fact]
    public void RegistersAnUninstallerForTheCurrentUser()
    {
        var directory = Path.Combine(root, "Aetherion");
        UninstallRegistration.Register(directory, registryPath);
        using (var entry = Registry.CurrentUser.OpenSubKey(registryPath))
        {
            Assert.NotNull(entry);
            Assert.Equal(directory, entry!.GetValue("InstallLocation"));
            Assert.Equal(Path.Combine(directory, "Aetherion.exe"), entry.GetValue("DisplayIcon"));
            Assert.Equal(
                $"\"{Path.Combine(directory, "Aetherion.Setup.exe")}\" --uninstall --install-dir \"{directory}\"",
                entry.GetValue("UninstallString"));
            Assert.Equal(1, entry.GetValue("NoModify"));
            Assert.Equal(1, entry.GetValue("NoRepair"));
        }

        UninstallRegistration.Remove(directory, registryPath);

        Assert.Null(Registry.CurrentUser.OpenSubKey(registryPath));
    }

    [Fact]
    public void DoesNotRemoveRegistrationForAnotherInstallation()
    {
        var registeredDirectory = Path.Combine(root, "Original");
        UninstallRegistration.Register(registeredDirectory, registryPath);

        Assert.Throws<InvalidOperationException>(() =>
            UninstallRegistration.Remove(Path.Combine(root, "Other"), registryPath));
        using var entry = Registry.CurrentUser.OpenSubKey(registryPath);
        Assert.NotNull(entry);
    }

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(registryPath, throwOnMissingSubKey: false);
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}
