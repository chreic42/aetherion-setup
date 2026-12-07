using Aetherion.Setup;
using Xunit;

namespace Aetherion.Setup.Tests;

public sealed class SetupOptionsTests
{
    [Fact]
    public void ParsesUninstallWithAnExplicitInstallDirectory()
    {
        var options = SetupOptions.Parse(["--uninstall", "--install-dir", @"C:\Games\Aetherion"]);

        Assert.True(options.Uninstall);
        Assert.Equal(@"C:\Games\Aetherion", options.InstallDirectory);
        Assert.Null(options.WaitProcessId);
    }

    [Fact]
    public void RejectsUninstallWithAGameProcessWaitRequest()
    {
        Assert.Throws<ArgumentException>(() =>
            SetupOptions.Parse(["--uninstall", "--install-dir", @"C:\Games\Aetherion", "--wait-pid", "1234"]));
    }
}
