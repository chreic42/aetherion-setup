using System.Diagnostics;
using System.Text.Json;
using ICSharpCode.SharpZipLib.Zip;

namespace Aetherion.Setup;

internal static class Installation
{
    private const string ManifestName = ".aetherion-install.json";
    private const string BackupSuffix = ".aetherion-backup";
    private const string PlaytestKeyAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    internal static string NormalizeKey(string key)
    {
        var normalized = new string(key
            .Where(character => character != '-' && !char.IsWhiteSpace(character))
            .Select(char.ToUpperInvariant)
            .ToArray());
        if (normalized.Length != 12 || normalized.Any(character => !PlaytestKeyAlphabet.Contains(character)))
            throw new FormatException("The playtest key must contain 12 characters from the supported alphabet.");
        return normalized;
    }

    internal static string ValidateDirectory(string directory)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (string.Equals(full, Path.GetPathRoot(full), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The installation directory cannot be a drive root.");
        for (var current = full; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if ((Directory.Exists(current) || File.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException($"Installation paths cannot contain links: {current}");
        }
        return full;
    }

    internal static bool IsInstalled(string directory) => File.Exists(Path.Combine(directory, ManifestName));

    internal static FileStream Lock(string directory)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(directory)!);
        try
        {
            return new FileStream(directory + ".aetherion-setup.lock", FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new IOException("Another setup may already be working on this installation.", ex);
        }
    }

    internal static void RecoverInterruptedUpdate(string directory)
    {
        var backup = directory + BackupSuffix;
        if (!Directory.Exists(backup))
            return;
        ValidateDirectory(backup);
        if (!IsInstalled(backup))
            throw new InvalidOperationException($"The backup path is not a managed installation: {backup}");
        if (Directory.Exists(directory))
            throw new InvalidOperationException($"Both the installation and its backup exist. Resolve them manually before continuing: {backup}");
        Directory.Move(backup, directory);
    }

    internal static void EnsureFreeSpace(string path, long required)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path))
            ?? throw new InvalidOperationException("Could not determine the target drive.");
        var drive = new DriveInfo(root);
        if (drive.AvailableFreeSpace < required)
            throw new IOException($"Not enough free space on {root}. Required: {required} bytes; available: {drive.AvailableFreeSpace} bytes.");
    }

    internal static async Task InstallAsync(string directory, string archive, string key, int? waitProcessId)
    {
        key = NormalizeKey(key);
        directory = ValidateDirectory(directory);
        RecoverInterruptedUpdate(directory);
        var parent = Path.GetDirectoryName(directory)
            ?? throw new InvalidOperationException("The installation directory has no parent.");
        Directory.CreateDirectory(parent);
        var existing = Directory.Exists(directory);
        if (existing && !IsInstalled(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException("The selected directory is not empty and is not an Aetherion installation.");
        var oldFiles = existing && IsInstalled(directory) ? ReadManifest(directory) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stage = Path.Combine(parent, $".aetherion-staging-{Guid.NewGuid():N}");
        var backup = directory + BackupSuffix;
        try
        {
            using var zip = new ZipFile(archive) { Password = key };
            var entries = GetPackageEntries(zip);
            var oldData = existing ? EnumeratePreservedFiles(directory, oldFiles, entries.Keys) : [];
            var required = checked(entries.Values.Sum(entry => entry.Size) + oldData.Sum(file => file.Length));
            EnsureFreeSpace(stage, required);
            Directory.CreateDirectory(stage);
            foreach (var (relative, entry) in entries)
            {
                var destination = Path.Combine(stage, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                await using var input = zip.GetInputStream(entry);
                await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
                var buffer = new byte[81920];
                long extracted = 0;
                int read;
                while ((read = await input.ReadAsync(buffer)) > 0)
                {
                    extracted = checked(extracted + read);
                    if (extracted > entry.Size)
                        throw new InvalidDataException($"Package entry exceeds its declared size: {entry.Name}");
                    await output.WriteAsync(buffer.AsMemory(0, read));
                }
                if (extracted != entry.Size)
                    throw new InvalidDataException($"Package entry has an unexpected size: {entry.Name}");
            }

            await WaitForGameAsync(directory, waitProcessId);
            if (existing)
            {
                oldData = EnumeratePreservedFiles(directory, oldFiles, entries.Keys);
                EnsureFreeSpace(stage, oldData.Sum(file => file.Length));
                foreach (var file in oldData)
                {
                    var target = Path.Combine(stage, file.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file.FullPath, target);
                }
            }
            await File.WriteAllTextAsync(Path.Combine(stage, ManifestName),
                JsonSerializer.Serialize(new InstallManifest(entries.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray())));

            if (existing && IsInstalled(directory))
                Directory.Move(directory, backup);
            else if (existing)
                Directory.Delete(directory);
            try
            {
                Directory.Move(stage, directory);
            }
            catch
            {
                if (Directory.Exists(backup) && !Directory.Exists(directory))
                    Directory.Move(backup, directory);
                throw;
            }
            if (Directory.Exists(backup))
                Directory.Delete(backup, recursive: true);
        }
        finally
        {
            if (Directory.Exists(stage))
                Directory.Delete(stage, recursive: true);
        }
    }

    internal static async Task UninstallAsync(string directory)
    {
        directory = ValidateDirectory(directory);
        RecoverInterruptedUpdate(directory);
        if (!IsInstalled(directory))
            throw new InvalidOperationException($"Aetherion is not installed in {directory}.");

        var files = ReadManifest(directory);
        foreach (var relative in files)
        {
            var path = Path.Combine(directory, relative);
            EnsureNoReparsePoints(directory, path);
        }

        await WaitForGameAsync(directory, null);
        foreach (var relative in files)
        {
            var path = Path.Combine(directory, relative);
            if (File.Exists(path))
                File.Delete(path);
        }
        File.Delete(Path.Combine(directory, ManifestName));

        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { directory };
        foreach (var relative in files)
        {
            for (var current = Path.GetDirectoryName(Path.Combine(directory, relative));
                 current is not null && current.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                 current = Path.GetDirectoryName(current))
                directories.Add(current);
        }
        foreach (var path in directories.OrderByDescending(path => path.Length))
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                Directory.Delete(path);
        }
    }

    private static void EnsureNoReparsePoints(string root, string path)
    {
        for (var current = path; current is not null && current.StartsWith(root, StringComparison.OrdinalIgnoreCase);
             current = Path.GetDirectoryName(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException($"The installation contains a link: {current}");
        }
    }

    private static Dictionary<string, ZipEntry> GetPackageEntries(ZipFile zip)
    {
        var entries = new Dictionary<string, ZipEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (ZipEntry entry in zip)
        {
            if (entry.IsDirectory)
                continue;
            if (!entry.IsFile || !entry.IsCrypted || entry.AESKeySize != 256 || entry.Size < 0 ||
                ((entry.ExternalFileAttributes >> 16) & 0xF000) == 0xA000)
                throw new InvalidDataException($"Invalid or unencrypted package entry: {entry.Name}");
            string relative;
            if (entry.Name.StartsWith("Aetherion/", StringComparison.Ordinal))
                relative = entry.Name["Aetherion/".Length..];
            else if (entry.Name == "Aetherion.Setup.exe")
                relative = entry.Name;
            else
                throw new InvalidDataException($"Unexpected package entry: {entry.Name}");
            relative = ValidateRelativePath(relative);
            if (relative.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) || !entries.TryAdd(relative, entry))
                throw new InvalidDataException($"Duplicate or reserved package entry: {entry.Name}");
        }
        if (!entries.ContainsKey("Aetherion.exe") ||
            !entries.ContainsKey(Path.Combine("data_Aetherion_windows_x86_64", "Aetherion.dll")) ||
            !entries.ContainsKey("Aetherion.Setup.exe"))
            throw new InvalidDataException("The package is missing the game or setup executable.");
        return entries;
    }

    private static string ValidateRelativePath(string path)
    {
        var parts = path.Replace('\\', '/').Split('/');
        foreach (var part in parts)
        {
            var stem = part.Split('.')[0];
            if (part.Length == 0 || part is "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                stem.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                stem.Equals("NUL", StringComparison.OrdinalIgnoreCase) ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                 stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)) && stem[3] is >= '1' and <= '9'))
                throw new InvalidDataException($"Unsafe package or manifest path: {path}");
        }
        return Path.Combine(parts);
    }

    private static HashSet<string> ReadManifest(string directory)
    {
        var manifest = JsonSerializer.Deserialize<InstallManifest>(File.ReadAllText(Path.Combine(directory, ManifestName)))
            ?? throw new InvalidDataException("Installation manifest is invalid.");
        if (manifest.Files is null)
            throw new InvalidDataException("Installation manifest has no file list.");
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in manifest.Files)
        {
            var relative = ValidateRelativePath(path);
            if (relative.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) || !files.Add(relative))
                throw new InvalidDataException("Installation manifest contains duplicate or reserved paths.");
        }
        return files;
    }

    private static List<PreservedFile> EnumeratePreservedFiles(string root, HashSet<string> managed, IEnumerable<string> newFiles)
    {
        var newPaths = new HashSet<string>(newFiles, StringComparer.OrdinalIgnoreCase);
        var result = new List<PreservedFile>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException($"The installation contains a link: {path}");
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    pending.Push(path);
                    continue;
                }
                var relative = ValidateRelativePath(Path.GetRelativePath(root, path));
                if (relative.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) || managed.Contains(relative))
                    continue;
                if (newPaths.Contains(relative))
                    throw new InvalidOperationException($"The update would overwrite an unmanaged file: {relative}");
                result.Add(new PreservedFile(path, relative, new FileInfo(path).Length));
            }
        }
        return result;
    }

    private static async Task WaitForGameAsync(string directory, int? processId)
    {
        var expected = Path.Combine(directory, "Aetherion.exe");
        if (processId is int id)
        {
            Process? process;
            try { process = Process.GetProcessById(id); }
            catch (ArgumentException) { process = null; }
            if (process is not null)
            {
                using (process)
                {
                    if (!string.Equals(process.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The specified process is not the installed Aetherion game.");
                    await process.WaitForExitAsync();
                }
            }
        }
        foreach (var process in Process.GetProcessesByName("Aetherion"))
        {
            using (process)
            {
                if (string.Equals(process.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase))
                    await process.WaitForExitAsync();
            }
        }
    }

    private sealed record InstallManifest(string[] Files);
    private sealed record PreservedFile(string FullPath, string RelativePath, long Length);
}
