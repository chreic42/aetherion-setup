using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Aetherion.Setup;

internal sealed record PlaytestRelease(string Tag, string Notes, Uri DownloadUrl, long Size, string Sha256);

internal sealed class ReleaseClient(HttpClient client) : IDisposable
{
    private const string AssetName = "Aetherion-win-x64.zip";
    private const string ApiUrl = "https://api.github.com/repos/chreic42/aetherion-setup/releases/latest";

    internal static ReleaseClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Aetherion-Setup");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return new ReleaseClient(client);
    }

    internal async Task<PlaytestRelease> GetLatestAsync()
    {
        using var response = await client.GetAsync(ApiUrl);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        var release = await JsonSerializer.DeserializeAsync<ReleaseResponse>(stream)
            ?? throw new InvalidDataException("GitHub returned an empty release.");
        if (release.Draft || release.Prerelease || string.IsNullOrWhiteSpace(release.Tag))
            throw new InvalidDataException("GitHub did not return a stable release.");
        var assets = release.Assets?.Where(asset => asset.Name == AssetName).ToArray() ?? [];
        if (assets.Length != 1 || assets[0].Size <= 0 ||
            !Uri.TryCreate(assets[0].Url, UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(url.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
            !url.AbsolutePath.StartsWith("/chreic42/aetherion-setup/releases/download/", StringComparison.Ordinal))
            throw new InvalidDataException("The release does not contain a valid playtest package.");
        var notes = release.Body ?? "";
        var hashes = Regex.Matches(notes, @"(?im)^([0-9a-f]{64})[ \t]+\*?Aetherion-win-x64\.zip[ \t]*\r?$");
        if (hashes.Count != 1)
            throw new InvalidDataException("The release notes must contain exactly one SHA-256 hash for the package.");
        return new PlaytestRelease(release.Tag, notes, url, assets[0].Size, hashes[0].Groups[1].Value);
    }

    internal async Task DownloadAsync(PlaytestRelease release, string destination, Action<long> progress)
    {
        Installation.EnsureFreeSpace(destination, release.Size);
        using var response = await client.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != release.Size)
            throw new InvalidDataException("The download size does not match the release metadata.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var source = await response.Content.ReadAsStreamAsync();
        await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            total = checked(total + read);
            if (total > release.Size)
                throw new InvalidDataException("The download is larger than the release metadata.");
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read));
            progress(total);
        }
        if (total != release.Size ||
            !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(release.Sha256)))
            throw new InvalidDataException("Package size or SHA-256 verification failed.");
    }

    public void Dispose() => client.Dispose();

    private sealed class ReleaseResponse
    {
        [JsonPropertyName("tag_name")] public string? Tag { get; set; }
        [JsonPropertyName("body")] public string? Body { get; set; }
        [JsonPropertyName("draft")] public bool Draft { get; set; }
        [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
        [JsonPropertyName("assets")] public AssetResponse[]? Assets { get; set; }
    }

    private sealed class AssetResponse
    {
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("browser_download_url")] public string? Url { get; set; }
        [JsonPropertyName("size")] public long Size { get; set; }
    }
}
