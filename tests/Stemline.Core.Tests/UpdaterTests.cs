using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

public sealed class UpdaterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stemline-updater-tests-" + Guid.NewGuid().ToString("N"));

    public UpdaterTests()
    {
        Directory.CreateDirectory(_root);
        L.Language = AppLanguage.English;
    }

    public void Dispose()
    {
        L.Language = AppLanguage.English;
        try { Directory.Delete(_root, true); } catch { }
    }

    private static string ReleaseJson(string tag, string assetName, string downloadUrl, string? digest = null, bool draft = false, bool prerelease = false, string notes = "Release notes", string? sumsUrl = null)
    {
        var asset = $$"""{ "name": "{{assetName}}", "browser_download_url": "{{downloadUrl}}", "size": 11 {{(digest != null ? $", \"digest\": \"{digest}\"" : "")}} }""";
        var assets = asset;
        if (sumsUrl != null)
            assets += $$""", { "name": "SHA256SUMS", "browser_download_url": "{{sumsUrl}}", "size": 80 }""";
        return $$"""
        {
          "tag_name": "{{tag}}",
          "html_url": "https://github.com/QuityRolled/Stemline/releases/tag/{{tag}}",
          "body": "{{notes}}",
          "draft": {{(draft ? "true" : "false")}},
          "prerelease": {{(prerelease ? "true" : "false")}},
          "assets": [ {{assets}} ]
        }
        """;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, byte[] Body)> _routes = new();

        public void Add(string url, string body, HttpStatusCode status = HttpStatusCode.OK) =>
            _routes[url] = (status, Encoding.UTF8.GetBytes(body));

        public void Add(string url, byte[] body) => _routes[url] = (HttpStatusCode.OK, body);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (!_routes.TryGetValue(url, out var route))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            var response = new HttpResponseMessage(route.Status)
            {
                Content = new ByteArrayContent(route.Body),
                RequestMessage = request,
            };
            return Task.FromResult(response);
        }
    }

    [Theory]
    [InlineData("1.5.0", "1.5.0", 0)]
    [InlineData("v1.6.0", "1.5.0", 1)]
    [InlineData("1.5.0", "1.5.1", -1)]
    [InlineData("1.10.0", "1.9.9", 1)]
    [InlineData("2.0.0", "1.99.99", 1)]
    [InlineData("1.5.0-beta.1", "1.5.0", -1)]
    [InlineData("1.5.0", "1.5.0-rc.1", 1)]
    public void CompareVersions_HandlesSemverAndPrefix(string a, string b, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(UpdateService.CompareVersions(a, b)));
    }

    [Fact]
    public void ParseUpdate_SelectsPlatformAssetAndDigest()
    {
        var sha = new string('a', 64);
        var json = ReleaseJson("v1.6.0", "Stemline-win-x64.zip", "https://example.invalid/win.zip", "sha256:" + sha, notes: "New things");
        var update = UpdateService.ParseUpdate(json, "1.5.0", "Stemline-win-x64.zip", out var latest);
        Assert.NotNull(update);
        Assert.Equal("1.6.0", latest);
        Assert.Equal("1.6.0", update!.Version);
        Assert.Equal("New things", update.Notes);
        Assert.Equal("Stemline-win-x64.zip", update.AssetName);
        Assert.Equal("https://example.invalid/win.zip", update.AssetUrl);
        Assert.Equal(sha, update.Sha256);
        Assert.Equal("https://github.com/QuityRolled/Stemline/releases/tag/v1.6.0", update.ReleaseUrl);

        // Başka platformun paketi seçilmez.
        Assert.Null(UpdateService.ParseUpdate(json, "1.5.0", "Stemline-linux-x64.tar.gz", out latest));
        Assert.Equal("1.6.0", latest);
    }

    [Fact]
    public void ParseUpdate_ReturnsNullWhenNotNewerDraftOrPrerelease()
    {
        var same = ReleaseJson("v1.5.0", "Stemline-win-x64.zip", "https://example.invalid/a.zip");
        Assert.Null(UpdateService.ParseUpdate(same, "1.5.0", "Stemline-win-x64.zip", out _));
        var older = ReleaseJson("v1.4.9", "Stemline-win-x64.zip", "https://example.invalid/a.zip");
        Assert.Null(UpdateService.ParseUpdate(older, "1.5.0", "Stemline-win-x64.zip", out _));
        var draft = ReleaseJson("v9.0.0", "Stemline-win-x64.zip", "https://example.invalid/a.zip", draft: true);
        Assert.Null(UpdateService.ParseUpdate(draft, "1.5.0", "Stemline-win-x64.zip", out _));
        var pre = ReleaseJson("v9.0.0", "Stemline-win-x64.zip", "https://example.invalid/a.zip", prerelease: true);
        Assert.Null(UpdateService.ParseUpdate(pre, "1.5.0", "Stemline-win-x64.zip", out _));
    }

    [Fact]
    public void ResolveSha256_ReadsDigestAndSumsFile()
    {
        var hash = new string('b', 64);
        Assert.Equal(hash, UpdateService.ResolveSha256("sha256:" + hash, null, "a.zip"));
        Assert.Equal(hash, UpdateService.ResolveSha256("SHA256:" + hash.ToUpperInvariant(), null, "a.zip"));
        var sums = $"# checksums\n{new string('c', 64)}  other.zip\n{hash} *Stemline-linux-x64.tar.gz\n";
        Assert.Equal(hash, UpdateService.ResolveSha256(null, sums, "Stemline-linux-x64.tar.gz"));
        Assert.Null(UpdateService.ResolveSha256(null, sums, "missing.zip"));
        Assert.Null(UpdateService.ResolveSha256(null, "not a sums file", "a.zip"));
    }

    [Fact]
    public async Task CheckAsync_UsesLatestRelease_AndResolvesSumsWhenDigestMissing()
    {
        var assetName = UpdateService.AssetNameForCurrentPlatform();
        var bytes = Encoding.UTF8.GetBytes("hello world");
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var json = ReleaseJson("v1.7.0", assetName, "https://example.invalid/asset", notes: "Notes", sumsUrl: "https://example.invalid/SHA256SUMS");
        var handler = new StubHandler();
        handler.Add(UpdateService.DefaultReleaseApiUrl, json);
        handler.Add("https://example.invalid/SHA256SUMS", $"{sha}  {assetName}\n");
        handler.Add("https://example.invalid/asset", bytes);
        var service = new UpdateService(new HttpClient(handler), currentVersion: "1.5.0");

        var result = await service.CheckAsync();

        Assert.True(result.IsAvailable);
        Assert.Null(result.Error);
        Assert.Equal("1.5.0", result.CurrentVersion);
        Assert.Equal("1.7.0", result.LatestVersion);
        Assert.NotNull(result.Update);
        Assert.Equal(sha, result.Update!.Sha256);

        var target = Path.Combine(_root, "download.zip");
        var reports = new List<UpdateDownloadProgress>();
        var saved = await service.DownloadAsync(result.Update, target, new SyncProgress(reports.Add));
        Assert.Equal(target, saved);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(target));
        Assert.NotEmpty(reports);
        Assert.Equal(100, reports[^1].Percent);
    }

    [Fact]
    public async Task CheckAsync_ReportsHttpError_WithoutThrowing()
    {
        var handler = new StubHandler();
        var service = new UpdateService(new HttpClient(handler), currentVersion: "1.5.0");
        var result = await service.CheckAsync();
        Assert.False(result.IsAvailable);
        Assert.Contains("HTTP 404", result.Error);
    }

    [Fact]
    public async Task DownloadAsync_RejectsShaMismatch_AndLeavesNoPartFile()
    {
        var bytes = Encoding.UTF8.GetBytes("hello world");
        var handler = new StubHandler();
        handler.Add("https://example.invalid/asset", bytes);
        var service = new UpdateService(new HttpClient(handler), currentVersion: "1.5.0");
        var info = new UpdateInfo("1.6.0", "notes", "a.zip", "https://example.invalid/asset", bytes.Length, new string('0', 64), "");
        var target = Path.Combine(_root, "bad.zip");

        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadAsync(info, target));

        Assert.False(File.Exists(target));
        Assert.False(File.Exists(target + ".part"));
    }

    [Fact]
    public void UpdatePackage_ExtractsRootFolderAndAppliesFiles()
    {
        var archive = Path.Combine(_root, "Stemline-linux-x64.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create))
        {
            using (var stream = zip.CreateEntry("Stemline-linux-x64/Stemline").Open())
            using (var writer = new StreamWriter(stream))
                writer.Write("new-binary");
            using (var stream = zip.CreateEntry("Stemline-linux-x64/sub/readme.txt").Open())
            using (var writer = new StreamWriter(stream))
                writer.Write("docs");
        }

        var staging = Path.Combine(_root, "staging");
        UpdatePackage.Extract(archive, staging);
        Assert.True(File.Exists(Path.Combine(staging, "Stemline")));
        Assert.True(File.Exists(Path.Combine(staging, "sub", "readme.txt")));
        Assert.False(Directory.Exists(Path.Combine(staging, "Stemline-linux-x64")));

        var target = Path.Combine(_root, "installed");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "settings.json"), "keep me");
        File.WriteAllText(Path.Combine(target, "Stemline"), "old-binary");
        UpdatePackage.Apply(staging, target);

        Assert.Equal("new-binary", File.ReadAllText(Path.Combine(target, "Stemline")));
        Assert.Equal("docs", File.ReadAllText(Path.Combine(target, "sub", "readme.txt")));
        Assert.Equal("keep me", File.ReadAllText(Path.Combine(target, "settings.json")));
    }

    [Fact]
    public void SettingsStore_RoundTripsUpdatePreferences()
    {
        var store = new SettingsStore(Path.Combine(_root, "config"), useDpapi: false);
        var stamp = "2027-01-02T10:00:00.0000000+00:00";
        store.Save(new AppSettings { ApiKey = "k", OutputFolder = Path.Combine(_root, "out"), AutoUpdateCheck = false, LastUpdateCheckUtc = stamp });
        var loaded = store.Load();
        Assert.False(loaded.AutoUpdateCheck);
        Assert.Equal(stamp, loaded.LastUpdateCheckUtc);

        // Eski ayar dosyalarında alan yoksa otomatik kontrol açıktır.
        var legacy = Path.Combine(_root, "legacy");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "settings.json"), """{ "apiKeyProtected": "", "serverId": "global" }""");
        var legacyLoaded = new SettingsStore(legacy, useDpapi: false).Load();
        Assert.True(legacyLoaded.AutoUpdateCheck);
        Assert.Equal("", legacyLoaded.LastUpdateCheckUtc);
    }

    private sealed class SyncProgress(Action<UpdateDownloadProgress> onReport) : IProgress<UpdateDownloadProgress>
    {
        public void Report(UpdateDownloadProgress value) => onReport(value);
    }
}
