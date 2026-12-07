using System.Diagnostics;
using System.Security.Cryptography;
using Spectre.Console;

namespace Aetherion.Setup;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Aetherion Setup requires Windows.");

            var options = SetupOptions.Parse(args);
            if (!options.Worker && RelaunchFromTemporaryCopy(args))
                return 0;

            await RunAsync(options);
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Setup failed:[/] {Markup.Escape(ex.Message)}");
            if (!Console.IsInputRedirected)
                AnsiConsole.Prompt(new TextPrompt<string>("Press Enter to exit.").AllowEmpty());
            return 1;
        }
    }

    private static bool RelaunchFromTemporaryCopy(string[] args)
    {
        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("Could not locate the setup executable.");
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Aetherion.Setup.dll")) ||
            !string.Equals(Path.GetFileName(executable), "Aetherion.Setup.exe", StringComparison.OrdinalIgnoreCase))
            return false;

        var directory = Path.Combine(Path.GetTempPath(), "AetherionSetup", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var copy = Path.Combine(directory, "Aetherion.Setup.exe");
        File.Copy(executable, copy);
        var start = new ProcessStartInfo(copy) { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() };
        start.ArgumentList.Add("--worker");
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        _ = Process.Start(start) ?? throw new InvalidOperationException("Could not start the temporary setup process.");
        return true;
    }

    private static async Task RunAsync(SetupOptions options)
    {
        AnsiConsole.Write(new Rule("[teal]Aetherion Setup[/]").RuleStyle("teal"));
        var settings = SetupSettings.Load();
        var suggested = options.InstallDirectory ?? settings.InstallDirectory
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Aetherion");
        var directory = options.InstallDirectory is not null
            ? suggested
            : AnsiConsole.Prompt(new TextPrompt<string>("Installation directory:").DefaultValue(suggested));
        directory = Installation.ValidateDirectory(directory);
        using var installationLock = Installation.Lock(directory);
        Installation.RecoverInterruptedUpdate(directory);

        var installed = Installation.IsInstalled(directory);
        AnsiConsole.MarkupLine(installed ? "[teal]Existing installation detected.[/]" : "[teal]New installation.[/]");

        using var client = ReleaseClient.Create();
        var release = await AnsiConsole.Status().Spinner(Spinner.Known.Dots)
            .StartAsync("Checking GitHub Releases...", _ => client.GetLatestAsync());
        AnsiConsole.MarkupLine($"[teal]Available version:[/] {Markup.Escape(release.Tag)}");
        if (!string.IsNullOrWhiteSpace(release.Notes))
            AnsiConsole.WriteLine(release.Notes);
        if (!AnsiConsole.Confirm(installed ? "Install this update?" : "Install this version?", false))
            return;

        string? savedKey = null;
        if (File.Exists(SetupSettings.KeyPath))
        {
            try
            {
                savedKey = Installation.NormalizeKey(SetupSettings.LoadKey());
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                AnsiConsole.MarkupLine($"[yellow]Saved key is unavailable or invalid: {Markup.Escape(ex.Message)}[/]");
            }
        }
        var useSavedKey = savedKey is not null && AnsiConsole.Confirm("Use the saved playtest key?", true);
        var key = useSavedKey
            ? savedKey!
            : Installation.NormalizeKey(AnsiConsole.Prompt(
                new TextPrompt<string>("Playtest access key (XXXX-XXXX-XXXX):").Secret()));

        var archive = Path.Combine(Path.GetTempPath(), $"aetherion-{Guid.NewGuid():N}.zip");
        try
        {
            await AnsiConsole.Progress().AutoClear(false).StartAsync(async context =>
            {
                var task = context.AddTask("Downloading package", maxValue: release.Size);
                await client.DownloadAsync(release, archive, bytes => task.Value = bytes);
                task.Value = release.Size;
            });

            await AnsiConsole.Status().Spinner(Spinner.Known.Dots).StartAsync("Preparing installation...", async _ =>
            {
                await Installation.InstallAsync(directory, archive, key, options.WaitProcessId);
            });
            try
            {
                SetupSettings.Save(directory, key);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                throw new InvalidOperationException($"The game was installed, but setup could not save the installation path or playtest key: {ex.Message}", ex);
            }
        }
        finally
        {
            if (File.Exists(archive))
                File.Delete(archive);
        }

        AnsiConsole.MarkupLine("[green]Installation completed successfully.[/]");
        if (AnsiConsole.Confirm("Launch Aetherion now?", true))
        {
            var game = Path.Combine(directory, "Aetherion.exe");
            _ = Process.Start(new ProcessStartInfo(game) { UseShellExecute = true, WorkingDirectory = directory })
                ?? throw new InvalidOperationException("Could not start Aetherion.");
        }
    }
}

internal sealed record SetupOptions(bool Worker, string? InstallDirectory, int? WaitProcessId)
{
    internal static SetupOptions Parse(string[] args)
    {
        bool worker = false;
        string? directory = null;
        int? processId = null;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--worker" when !worker:
                    worker = true;
                    break;
                case "--install-dir" when directory is null && i + 1 < args.Length:
                    directory = args[++i];
                    break;
                case "--wait-pid" when processId is null && i + 1 < args.Length
                    && int.TryParse(args[++i], out var parsed) && parsed > 0:
                    processId = parsed;
                    break;
                default:
                    throw new ArgumentException("Usage: Aetherion.Setup.exe [--install-dir <directory>] [--wait-pid <game-pid>]");
            }
        }
        if (processId is not null && directory is null)
            throw new ArgumentException("--wait-pid requires --install-dir.");
        return new SetupOptions(worker, directory, processId);
    }
}
