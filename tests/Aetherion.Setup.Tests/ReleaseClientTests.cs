using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aetherion.Setup;
using Xunit;

namespace Aetherion.Setup.Tests;

public sealed class ReleaseClientTests
{
    [Fact]
    public async Task DownloadsAndVerifiesPackageFromStableRelease()
    {
        var bytes = Encoding.UTF8.GetBytes("package");
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        using var client = Client(bytes, hash);
        var release = await client.GetLatestAsync();
        var path = Path.Combine(Path.GetTempPath(), $"aetherion-download-test-{Guid.NewGuid():N}");
        try
        {
            long progress = 0;
            await client.DownloadAsync(release, path, value => progress = value);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path));
            Assert.Equal(bytes.Length, progress);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task RejectsPackageWithIncorrectHash()
    {
        using var client = Client(Encoding.UTF8.GetBytes("package"), new string('0', 64));
        var release = await client.GetLatestAsync();
        var path = Path.Combine(Path.GetTempPath(), $"aetherion-download-test-{Guid.NewGuid():N}");
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(release, path, _ => { }));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task RejectsMissingOrAmbiguousPackageHash()
    {
        using var client = Client(Encoding.UTF8.GetBytes("package"), "not-a-hash");
        await Assert.ThrowsAsync<InvalidDataException>(() => client.GetLatestAsync());
    }

    private static ReleaseClient Client(byte[] bytes, string hash)
    {
        var release = JsonSerializer.Serialize(new
        {
            tag_name = "v1.0.0",
            body = $"{hash}  Aetherion-win-x64.zip\n",
            draft = false,
            prerelease = false,
            assets = new[] { new { name = "Aetherion-win-x64.zip", browser_download_url = "https://github.com/chreic42/aetherion-setup/releases/download/v1.0.0/Aetherion-win-x64.zip", size = bytes.Length } }
        });
        return new ReleaseClient(new HttpClient(new StubHandler(release, bytes)));
    }

    private sealed class StubHandler(string release, byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = request.RequestUri!.Host == "api.github.com"
                    ? new StringContent(release, Encoding.UTF8, "application/json")
                    : new ByteArrayContent(bytes)
            });
    }
}
