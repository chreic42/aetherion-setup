using Aetherion.Setup;
using Xunit;

namespace Aetherion.Setup.Tests;

public sealed class ApplicationShortcutsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"aetherion-shortcut-test-{Guid.NewGuid():N}");
    private readonly string game;

    public ApplicationShortcutsTests()
    {
        Directory.CreateDirectory(root);
        game = Path.Combine(root, "Aetherion.exe");
        File.WriteAllText(game, "game");
    }

    [Fact]
    public void CreatesDirectGameShortcutAndCanRemoveIt()
    {
        var shortcut = Path.Combine(root, "Start Menu", "Aetherion.lnk");

        Assert.True(ApplicationShortcuts.Create(game, shortcut));

        Assert.Equal(game, ApplicationShortcuts.GetTarget(shortcut));
        Assert.True(ApplicationShortcuts.RemoveIfTarget(shortcut, game));
        Assert.False(File.Exists(shortcut));
    }

    [Fact]
    public void PreservesExistingShortcutDuringUpdate()
    {
        var shortcut = Path.Combine(root, "Aetherion.lnk");
        Assert.True(ApplicationShortcuts.Create(game, shortcut));
        SetDescription(shortcut, "Custom user description");

        Assert.False(ApplicationShortcuts.Create(game, shortcut));

        Assert.Equal(game, ApplicationShortcuts.GetTarget(shortcut));
        Assert.Equal("Custom user description", GetDescription(shortcut));
    }

    [Fact]
    public void DoesNotOverwriteOrRemoveUnrelatedShortcut()
    {
        var otherGame = Path.Combine(root, "Other.exe");
        File.WriteAllText(otherGame, "other");
        var shortcut = Path.Combine(root, "Aetherion.lnk");
        Assert.True(ApplicationShortcuts.Create(otherGame, shortcut));

        Assert.Throws<IOException>(() => ApplicationShortcuts.Create(game, shortcut));
        Assert.False(ApplicationShortcuts.RemoveIfTarget(shortcut, game));
        Assert.Equal(otherGame, ApplicationShortcuts.GetTarget(shortcut));
    }

    private static void SetDescription(string path, string description)
    {
        dynamic shell = CreateShell();
        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            try
            {
                shortcut.Description = description;
                shortcut.Save();
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject((object)shortcut);
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject((object)shell);
        }
    }

    private static string GetDescription(string path)
    {
        dynamic shell = CreateShell();
        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            try
            {
                return (string)shortcut.Description;
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject((object)shortcut);
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject((object)shell);
        }
    }

    private static object CreateShell()
    {
        var type = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        return Activator.CreateInstance(type)
            ?? throw new InvalidOperationException("Could not start Windows Script Host.");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);
}
