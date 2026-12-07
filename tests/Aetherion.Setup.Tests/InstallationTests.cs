using System.Diagnostics;
using System.Text;
using Aetherion.Setup;
using ICSharpCode.SharpZipLib.Zip;
using Xunit;

namespace Aetherion.Setup.Tests;

public sealed class InstallationTests : IDisposable
{
    private const string Password = "ABCD-EFGH-JKMN";
    private readonly string root = Path.Combine(Path.GetTempPath(), $"aetherion-setup-test-{Guid.NewGuid():N}");

    public InstallationTests() => Directory.CreateDirectory(root);

    [Fact]
    public async Task UpdatePreservesUserFilesAndRemovesObsoleteManagedFiles()
    {
        var target = Path.Combine(root, "install");
        var first = Package("first.zip", ("Aetherion/obsolete.txt", "old"), ("Aetherion/Aetherion.exe", "first"));
        await Installation.InstallAsync(target, first, Password, null);
        Directory.CreateDirectory(Path.Combine(target, "saves"));
        await File.WriteAllTextAsync(Path.Combine(target, "saves", "slot1"), "save data");
        var second = Package("second.zip", ("Aetherion/Aetherion.exe", "second"));

        await Installation.InstallAsync(target, second, Password, null);

        Assert.Equal("second", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.exe")));
        Assert.Equal("save data", await File.ReadAllTextAsync(Path.Combine(target, "saves", "slot1")));
        Assert.False(File.Exists(Path.Combine(target, "obsolete.txt")));
        Assert.False(Directory.Exists(target + ".aetherion-backup"));
    }

    [Fact]
    public async Task WrongKeyLeavesExistingInstallationUntouched()
    {
        var target = Path.Combine(root, "install");
        var package = Package("game.zip", ("Aetherion/Aetherion.exe", "original"));
        await Installation.InstallAsync(target, package, Password, null);

        await Assert.ThrowsAsync<ZipException>(() => Installation.InstallAsync(target, package, "ZZZZ-ZZZZ-ZZZZ", null));

        Assert.Equal("original", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.exe")));
        Assert.True(Installation.IsInstalled(target));
        Assert.False(Directory.Exists(target + ".aetherion-backup"));
    }

    [Fact]
    public async Task RejectsUnmanagedFileCollisionWithoutReplacingInstallation()
    {
        var target = Path.Combine(root, "install");
        await Installation.InstallAsync(target, Package("first.zip", ("Aetherion/Aetherion.exe", "first")), Password, null);
        await File.WriteAllTextAsync(Path.Combine(target, "settings.json"), "user settings");
        var update = Package("update.zip", ("Aetherion/Aetherion.exe", "second"), ("Aetherion/settings.json", "package"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Installation.InstallAsync(target, update, Password, null));

        Assert.Equal("first", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.exe")));
        Assert.Equal("user settings", await File.ReadAllTextAsync(Path.Combine(target, "settings.json")));
    }

    [Fact]
    public async Task RejectsTraversalWithoutWritingOutsideInstallation()
    {
        var target = Path.Combine(root, "install");
        var package = Package("unsafe.zip", ("Aetherion/Aetherion.exe", "game"), ("Aetherion/../../escape.txt", "bad"));

        await Assert.ThrowsAsync<InvalidDataException>(() => Installation.InstallAsync(target, package, Password, null));

        Assert.False(File.Exists(Path.Combine(root, "escape.txt")));
        Assert.False(Directory.Exists(target));
    }

    [Fact]
    public async Task RejectsUnencryptedPackage()
    {
        var archive = Path.Combine(root, "plain.zip");
        using (var output = File.Create(archive))
        using (var zip = new ZipOutputStream(output))
        {
            zip.PutNextEntry(new ZipEntry("Aetherion/Aetherion.exe"));
            zip.Write(Encoding.UTF8.GetBytes("game"));
            zip.CloseEntry();
            zip.Finish();
        }

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Installation.InstallAsync(Path.Combine(root, "install"), archive, Password, null));
    }

    [Fact]
    public async Task RefusesToWaitForAnUnrelatedProcess()
    {
        var target = Path.Combine(root, "install");
        var package = Package("game.zip", ("Aetherion/Aetherion.exe", "game"));
        await Installation.InstallAsync(target, package, Password, null);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Installation.InstallAsync(target, package, Password, Environment.ProcessId));

        Assert.Equal("game", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.exe")));
    }

    [Fact]
    public async Task RecoversInterruptedDirectorySwap()
    {
        var target = Path.Combine(root, "install");
        await Installation.InstallAsync(target, Package("game.zip", ("Aetherion/Aetherion.exe", "game")), Password, null);
        Directory.Move(target, target + ".aetherion-backup");

        Installation.RecoverInterruptedUpdate(target);

        Assert.Equal("game", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.exe")));
    }

    [Fact]
    public async Task DoesNotOverwriteEitherDirectoryWhenBackupAndInstallationExist()
    {
        var target = Path.Combine(root, "install");
        await Installation.InstallAsync(target, Package("game.zip", ("Aetherion/Aetherion.exe", "game")), Password, null);
        Directory.Move(target, target + ".aetherion-backup");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "important.txt"), "keep");

        Assert.Throws<InvalidOperationException>(() => Installation.RecoverInterruptedUpdate(target));

        Assert.Equal("keep", await File.ReadAllTextAsync(Path.Combine(target, "important.txt")));
        Assert.True(Installation.IsInstalled(target + ".aetherion-backup"));
    }

    [Fact]
    public void PreventsConcurrentInstallersForSameDirectory()
    {
        var target = Path.Combine(root, "install");
        using var first = Installation.Lock(target);
        Assert.Throws<IOException>(() => Installation.Lock(target));
    }

    [Fact]
    public async Task RefusesExistingUnmanagedDirectory()
    {
        var target = Path.Combine(root, "install");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "important.txt"), "keep");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Installation.InstallAsync(target, Package("game.zip", ("Aetherion/Aetherion.exe", "game")), Password, null));

        Assert.Equal("keep", await File.ReadAllTextAsync(Path.Combine(target, "important.txt")));
    }

    [Fact]
    public async Task UninstallRemovesManagedFilesAndPreservesUserFiles()
    {
        var target = Path.Combine(root, "install");
        await Installation.InstallAsync(target, Package("game.zip", ("Aetherion/Aetherion.exe", "game")), Password, null);
        var save = Path.Combine(target, "saves", "slot1");
        Directory.CreateDirectory(Path.GetDirectoryName(save)!);
        await File.WriteAllTextAsync(save, "save data");
        await File.WriteAllTextAsync(Path.Combine(target, "custom.cfg"), "user settings");

        await Installation.UninstallAsync(target);

        Assert.False(File.Exists(Path.Combine(target, "Aetherion.exe")));
        Assert.False(File.Exists(Path.Combine(target, "Aetherion.Setup.exe")));
        Assert.False(File.Exists(Path.Combine(target, ".aetherion-install.json")));
        Assert.Equal("save data", await File.ReadAllTextAsync(save));
        Assert.Equal("user settings", await File.ReadAllTextAsync(Path.Combine(target, "custom.cfg")));
    }

    [Fact]
    public async Task UninstallRejectsAnUnmanagedDirectory()
    {
        var target = Path.Combine(root, "install");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "important.txt"), "keep");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Installation.UninstallAsync(target));

        Assert.Equal("keep", await File.ReadAllTextAsync(Path.Combine(target, "important.txt")));
    }

    [Theory]
    [InlineData(" abcd - efgh - jkmn ", "ABCDEFGHJKMN")]
    [InlineData("ABCD-EFGH-JKMN", "ABCDEFGHJKMN")]
    public void NormalizesFormattedPlaytestKeys(string input, string expected) =>
        Assert.Equal(expected, Installation.NormalizeKey(input));

    [Theory]
    [InlineData("")]
    [InlineData("ABCD-EFGH-JKM")]
    [InlineData("ABCD-EFGH-JKLM")]
    [InlineData("ABCD-EFGH-JKM0")]
    public void RejectsKeysOutsideTheSupportedAlphabet(string input) =>
        Assert.Throws<FormatException>(() => Installation.NormalizeKey(input));

    [Fact]
    public async Task InstallsAesPackageCreatedBySevenZip()
    {
        var source = Path.Combine(root, "source");
        var game = Path.Combine(source, "Aetherion");
        Directory.CreateDirectory(Path.Combine(game, "data_Aetherion_windows_x86_64"));
        await File.WriteAllTextAsync(Path.Combine(game, "Aetherion.exe"), "game");
        await File.WriteAllTextAsync(Path.Combine(game, "data_Aetherion_windows_x86_64", "Aetherion.dll"), "library");
        await File.WriteAllTextAsync(Path.Combine(source, "Aetherion.Setup.exe"), "setup");
        var archive = Path.Combine(root, "seven.zip");
        var executable = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe")
            : "7z";
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = source,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[]
        {
            "a", "-tzip", "-mem=AES256", $"-p{Installation.NormalizeKey(Password)}",
            archive, "Aetherion", "Aetherion.Setup.exe"
        })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start 7-Zip.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"{await stdout}\n{await stderr}");

        var target = Path.Combine(root, "install");
        await Installation.InstallAsync(target, archive, Password, null);

        Assert.Equal("game", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.exe")));
        Assert.Equal("setup", await File.ReadAllTextAsync(Path.Combine(target, "Aetherion.Setup.exe")));
    }

    private string Package(string name, params (string Name, string Content)[] files)
    {
        var path = Path.Combine(root, name);
        using var output = File.Create(path);
        using var zip = new ZipOutputStream(output) { Password = Installation.NormalizeKey(Password) };
        var required = new[]
        {
            ("Aetherion/data_Aetherion_windows_x86_64/Aetherion.dll", "library"),
            ("Aetherion.Setup.exe", "setup")
        };
        foreach (var (entryName, content) in files.Concat(required))
        {
            var entry = new ZipEntry(entryName) { AESKeySize = 256 };
            zip.PutNextEntry(entry);
            var bytes = Encoding.UTF8.GetBytes(content);
            zip.Write(bytes);
            zip.CloseEntry();
        }
        zip.Finish();
        return path;
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
