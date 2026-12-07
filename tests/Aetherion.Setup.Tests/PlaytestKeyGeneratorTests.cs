using System.Diagnostics;
using System.Text.RegularExpressions;
using Xunit;

namespace Aetherion.Setup.Tests;

public sealed class PlaytestKeyGeneratorTests
{
    [Fact]
    public async Task GeneratesRandomKeysInTheRequiredFormat()
    {
        var keys = new HashSet<string>();
        for (var i = 0; i < 3; i++)
        {
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            if (OperatingSystem.IsWindows())
            {
                start.ArgumentList.Add("-ExecutionPolicy");
                start.ArgumentList.Add("Bypass");
            }
            start.ArgumentList.Add("-File");
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "New-PlaytestKey.ps1"));

            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start PowerShell.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, $"Key generator failed: {await error}");
            var key = (await output).TrimEnd('\r', '\n');
            Assert.True(Regex.IsMatch(key, @"\A[A-HJKMNP-Z2-9]{4}(-[A-HJKMNP-Z2-9]{4}){2}\z"),
                "The generated key does not have the required format.");
            keys.Add(key);
        }

        Assert.Equal(3, keys.Count);
    }
}
