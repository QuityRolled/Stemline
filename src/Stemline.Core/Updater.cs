using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Stemline.Core;

/// <summary>GitHub Releases üzerinden bulunan bir güncelleme paketi.</summary>
public sealed record UpdateInfo(
    string Version,
    string Notes,
    string AssetName,
    string AssetUrl,
    long AssetSize,
    string? Sha256,
    string ReleaseUrl);

public sealed class UpdateCheckResult
{
    public bool IsAvailable { get; init; }
    public string CurrentVersion { get; init; } = "";
    public string LatestVersion { get; init; } = "";
    public UpdateInfo? Update { get; init; }
    public string? Error { get; init; }
}

public sealed record UpdateDownloadProgress(long BytesReceived, long TotalBytes)
{
    public double Fraction => TotalBytes > 0 ? Math.Clamp((double)BytesReceived / TotalBytes, 0, 1) : 0;
    public int Percent => (int)Math.Round(Fraction * 100);
}

public sealed record UpdateRestartRequest(string StagingDir, string TargetDir);

/// <summary>
/// GitHub Releases (QuityRolled/Stemline) güncelleme kontrolü, indirme ve SHA256 doğrulaması.
/// İndirme yalnızca çağıran kullanıcı onayından sonra <see cref="DownloadAsync"/> ile başlar.
/// </summary>
public class UpdateService
{
    public const string DefaultReleaseApiUrl = "https://api.github.com/repos/QuityRolled/Stemline/releases/latest";
    public const string WindowsAssetName = "Stemline-win-x64.zip";
    public const string LinuxAssetName = "Stemline-linux-x64.tar.gz";
    public const string ChecksumsAssetName = "SHA256SUMS";

    private readonly HttpClient _http;
    private readonly Uri _releaseApiUrl;
    private readonly string _userAgent;

    public string CurrentVersion { get; }

    public UpdateService(HttpClient? http = null, string? currentVersion = null, string? userAgent = null, Uri? releaseApiUrl = null)
    {
        _http = http ?? CreateDefaultClient();
        CurrentVersion = NormalizeVersion(currentVersion ?? AppVersion.Current);
        _userAgent = userAgent ?? $"Stemline-Updater/{CurrentVersion}";
        _releaseApiUrl = releaseApiUrl ?? new Uri(DefaultReleaseApiUrl);
    }

    public static HttpClient CreateDefaultClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Stemline-Updater");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string AssetNameForCurrentPlatform() =>
        OperatingSystem.IsWindows() ? WindowsAssetName : LinuxAssetName;

    public virtual async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _releaseApiUrl);
            request.Headers.UserAgent.ParseAdd(_userAgent);
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    CurrentVersion = CurrentVersion,
                    LatestVersion = CurrentVersion,
                    Error = $"GitHub Releases returned HTTP {(int)response.StatusCode}.",
                };
            }

            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var assetName = AssetNameForCurrentPlatform();
            var update = ParseUpdate(json, CurrentVersion, assetName, out var latestVersion);
            if (update == null)
            {
                return new UpdateCheckResult
                {
                    CurrentVersion = CurrentVersion,
                    LatestVersion = latestVersion,
                    Error = CompareVersions(latestVersion, CurrentVersion) > 0
                        ? $"No update asset ({assetName}) found for this platform."
                        : null,
                };
            }

            if (string.IsNullOrWhiteSpace(update.Sha256))
            {
                var sumsUrl = FindChecksumAssetUrl(json);
                if (sumsUrl != null)
                {
                    try
                    {
                        using var sumsResponse = await _http.GetAsync(sumsUrl, ct).ConfigureAwait(false);
                        if (sumsResponse.IsSuccessStatusCode)
                        {
                            var sums = await sumsResponse.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                            var sha = ResolveSha256(null, sums, update.AssetName);
                            if (!string.IsNullOrWhiteSpace(sha)) update = update with { Sha256 = sha };
                        }
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                    {
                        // SHA256SUMS alınamazsa indirme yine denenir; hash varsa indirme sırasında doğrulanır.
                    }
                }
            }

            return new UpdateCheckResult
            {
                IsAvailable = true,
                CurrentVersion = CurrentVersion,
                LatestVersion = update.Version,
                Update = update,
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or InvalidOperationException)
        {
            return new UpdateCheckResult
            {
                CurrentVersion = CurrentVersion,
                LatestVersion = CurrentVersion,
                Error = ex.Message,
            };
        }
    }

    /// <summary>GitHub release JSON'undan yeni sürüme ait paketi seçer. Sürüm güncel değilse null döner.</summary>
    public static UpdateInfo? ParseUpdate(string json, string currentVersion, string assetName, out string latestVersion)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
        var releaseUrl = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() ?? "" : "";
        var notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? "" : "";
        var draft = root.TryGetProperty("draft", out var draftEl) && draftEl.ValueKind == JsonValueKind.True;
        var prerelease = root.TryGetProperty("prerelease", out var preEl) && preEl.ValueKind == JsonValueKind.True;

        latestVersion = NormalizeVersion(tag);
        if (draft || prerelease || tag.Length == 0) return null;
        if (CompareVersions(latestVersion, currentVersion) <= 0) return null;

        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            if (!string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase)) continue;

            var downloadUrl = asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(downloadUrl)) continue;
            var size = asset.TryGetProperty("size", out var sizeEl) && sizeEl.TryGetInt64(out var s) ? s : 0;
            string? sha = null;
            if (asset.TryGetProperty("digest", out var digestEl) && digestEl.ValueKind == JsonValueKind.String)
            {
                var digest = digestEl.GetString() ?? "";
                if (digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    sha = digest["sha256:".Length..].Trim().ToLowerInvariant();
            }
            return new UpdateInfo(latestVersion, notes, name!, downloadUrl!, size, sha, releaseUrl);
        }
        return null;
    }

    public static string? FindChecksumAssetUrl(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
            if (!string.Equals(name, ChecksumsAssetName, StringComparison.OrdinalIgnoreCase)) continue;
            return asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() : null;
        }
        return null;
    }

    /// <summary>SHA256SUMS içeriğinden ("hash  dosya" satırları) dosyanın hash'ini bulur.</summary>
    public static string? ResolveSha256(string? assetDigest, string? sumsText, string assetName)
    {
        if (!string.IsNullOrWhiteSpace(assetDigest))
        {
            var d = assetDigest.Trim();
            if (d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) d = d["sha256:".Length..];
            return d.Trim().ToLowerInvariant();
        }
        if (string.IsNullOrWhiteSpace(sumsText)) return null;
        foreach (var raw in sumsText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) continue;
            var name = parts[1].Trim().TrimStart('*').Trim();
            if (name.EndsWith("/" + assetName, StringComparison.OrdinalIgnoreCase) || string.Equals(name, assetName, StringComparison.OrdinalIgnoreCase))
            {
                var hash = parts[0].Trim();
                if (hash.Length == 64 && hash.All(Uri.IsHexDigit)) return hash.ToLowerInvariant();
            }
        }
        return null;
    }

    public static string NormalizeVersion(string? version)
    {
        var v = (version ?? "").Trim();
        if (v.StartsWith('v') || v.StartsWith('V')) v = v[1..];
        return v;
    }

    /// <summary>Semver karşılaştırması: a &lt; b için negatif, eşit için 0, a &gt; b için pozitif.</summary>
    public static int CompareVersions(string? a, string? b)
    {
        var (coreA, preA) = SplitVersion(a);
        var (coreB, preB) = SplitVersion(b);
        var len = Math.Max(coreA.Count, coreB.Count);
        for (var i = 0; i < len; i++)
        {
            var x = i < coreA.Count ? coreA[i] : 0;
            var y = i < coreB.Count ? coreB[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        if (preA.Length == 0 && preB.Length == 0) return 0;
        if (preA.Length == 0) return 1; // kararlı sürüm ön sürümden yenidir
        if (preB.Length == 0) return -1;
        return string.Compare(preA, preB, StringComparison.OrdinalIgnoreCase);
    }

    private static (List<int> Core, string Pre) SplitVersion(string? version)
    {
        var v = NormalizeVersion(version);
        var plus = v.IndexOf('+');
        if (plus >= 0) v = v[..plus];
        var pre = "";
        var dash = v.IndexOf('-');
        if (dash >= 0)
        {
            pre = v[(dash + 1)..];
            v = v[..dash];
        }
        var core = new List<int>();
        foreach (var part in v.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var digits = new string(part.TakeWhile(char.IsDigit).ToArray());
            core.Add(int.TryParse(digits, out var n) ? n : 0);
        }
        return (core, pre);
    }

    /// <summary>Paketi indirir, SHA256'yı doğrular ve hedef dosyaya taşır.</summary>
    public virtual async Task<string> DownloadAsync(
        UpdateInfo info,
        string destinationPath,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (string.IsNullOrWhiteSpace(destinationPath)) throw new ArgumentException("Destination path is required.", nameof(destinationPath));
        var directory = Path.GetDirectoryName(Path.GetFullPath(destinationPath));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var partPath = destinationPath + ".part";
        var total = info.AssetSize;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, info.AssetUrl);
            request.Headers.UserAgent.ParseAdd(_userAgent);
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Download failed with HTTP {(int)response.StatusCode}.");

            total = response.Content.Headers.ContentLength ?? total;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var file = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                long received = 0;
                var lastReport = 0L;
                progress?.Report(new UpdateDownloadProgress(0, total));
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    sha.AppendData(buffer, 0, read);
                    received += read;
                    // Çok sık UI güncellemesi göndermemek için ~128 KB veya %1'de bir raporla.
                    if (received - lastReport >= 131_072 || received == total)
                    {
                        lastReport = received;
                        progress?.Report(new UpdateDownloadProgress(received, total));
                    }
                }
                await file.FlushAsync(ct).ConfigureAwait(false);
                progress?.Report(new UpdateDownloadProgress(received, total));

                var actual = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (!string.IsNullOrWhiteSpace(info.Sha256) &&
                    !string.Equals(actual, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"SHA256 mismatch: expected {info.Sha256}, got {actual}.");
                }
            }

            File.Move(partPath, destinationPath, overwrite: true);
            return destinationPath;
        }
        catch
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { /* temizlik en iyi çaba */ }
            throw;
        }
    }
}

/// <summary>İndirilen arşivi açar ve kurulu klasöre uygular. Kullanıcı verisine dokunmaz.</summary>
public static class UpdatePackage
{
    public static void Extract(string archivePath, string stagingDirectory)
    {
        if (!File.Exists(archivePath)) throw new FileNotFoundException("Update archive not found.", archivePath);
        var raw = stagingDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".raw";
        if (Directory.Exists(raw)) Directory.Delete(raw, recursive: true);
        if (Directory.Exists(stagingDirectory)) Directory.Delete(stagingDirectory, recursive: true);
        Directory.CreateDirectory(raw);

        try
        {
            var lower = archivePath.ToLowerInvariant();
            if (lower.EndsWith(".zip", StringComparison.Ordinal))
            {
                ZipFile.ExtractToDirectory(archivePath, raw, overwriteFiles: true);
            }
            else if (lower.EndsWith(".tar.gz", StringComparison.Ordinal) || lower.EndsWith(".tgz", StringComparison.Ordinal))
            {
                using var file = File.OpenRead(archivePath);
                using var gzip = new GZipStream(file, CompressionMode.Decompress);
                TarFile.ExtractToDirectory(gzip, raw, overwriteFiles: true);
            }
            else
            {
                throw new InvalidDataException($"Unsupported update archive: {Path.GetFileName(archivePath)}");
            }

            // Arşiv tek bir kök klasör içeriyorsa (ör. Stemline-linux-x64/) içeriğini düzleştir.
            var entries = Directory.GetFileSystemEntries(raw);
            var root = raw;
            if (entries.Length == 1 && Directory.Exists(entries[0]))
                root = entries[0];

            Directory.CreateDirectory(stagingDirectory);
            foreach (var entry in Directory.GetFileSystemEntries(root))
            {
                var target = Path.Combine(stagingDirectory, Path.GetFileName(entry));
                if (Directory.Exists(entry)) CopyDirectory(entry, target);
                else File.Copy(entry, target, overwrite: true);
            }
        }
        finally
        {
            try { if (Directory.Exists(raw)) Directory.Delete(raw, recursive: true); } catch { /* en iyi çaba */ }
        }
    }

    public static void Apply(string stagingDirectory, string targetDirectory)
    {
        if (!Directory.Exists(stagingDirectory))
            throw new DirectoryNotFoundException($"Update staging folder not found: {stagingDirectory}");
        if (string.IsNullOrWhiteSpace(targetDirectory))
            throw new ArgumentException("Target directory is required.", nameof(targetDirectory));
        Directory.CreateDirectory(targetDirectory);
        foreach (var source in Directory.EnumerateFiles(stagingDirectory, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(stagingDirectory, source);
            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
                throw new InvalidDataException("Update package contains an unsafe path.");
            var target = Path.Combine(targetDirectory, relative);
            var parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.Copy(source, target, overwrite: true);
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(source, dir)));
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            File.Copy(file, dst, overwrite: true);
        }
    }
}

/// <summary>Güncellemeyi uygulayan geçici helper sürecini başlatır ve --apply-update akışını yürütür.</summary>
public static class UpdateRestart
{
    public const string ApplyArgument = "--apply-update";

    /// <summary>Çalışan exe'yi geçici bir helper kopyasına alır, onu başlatır ve true döner.</summary>
    public static bool Launch(string stagingDirectory, string targetDirectory, string? currentExecutablePath = null)
    {
        var exe = currentExecutablePath ?? Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            throw new InvalidOperationException("Current executable path could not be resolved.");
        var suffix = OperatingSystem.IsWindows() ? ".exe" : "";
        var helper = Path.Combine(Path.GetTempPath(), $"Stemline-updater-{Environment.ProcessId}{suffix}");
        File.Copy(exe, helper, overwrite: true);
        if (!OperatingSystem.IsWindows())
        {
            try { File.SetUnixFileMode(helper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            catch { /* izinler zaten korunmuş olabilir */ }
        }

        var psi = new ProcessStartInfo
        {
            FileName = helper,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        };
        psi.ArgumentList.Add(ApplyArgument);
        psi.ArgumentList.Add(stagingDirectory);
        psi.ArgumentList.Add(targetDirectory);
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        var process = Process.Start(psi);
        return process != null;
    }

    /// <summary>Helper süreci: ana süreç kapanınca yeni dosyaları kopyalar ve uygulamayı yeniden başlatır.</summary>
    public static int RunApplyHelper(string[] args)
    {
        if (args.Length < 3) return 2;
        var staging = args[0];
        var target = args[1];
        if (!int.TryParse(args[2], out var pid)) return 2;

        for (var i = 0; i < 450; i++)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited) break;
            }
            catch (ArgumentException)
            {
                break;
            }
            catch (InvalidOperationException)
            {
                break;
            }
            Thread.Sleep(200);
        }
        Thread.Sleep(350);

        try
        {
            UpdatePackage.Apply(staging, target);
            var appName = OperatingSystem.IsWindows() ? "Stemline.exe" : "Stemline";
            var appPath = Path.Combine(target, appName);
            if (File.Exists(appPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = appPath,
                    WorkingDirectory = target,
                    UseShellExecute = true,
                });
            }
            try { Directory.Delete(staging, recursive: true); } catch { /* en iyi çaba */ }
            try { File.Delete(Environment.ProcessPath!); } catch { /* kendi dosyası kilitli olabilir */ }
            return 0;
        }
        catch (Exception ex)
        {
            try
            {
                var log = Path.Combine(Path.GetTempPath(), "stemline-update-error.log");
                File.WriteAllText(log, $"{DateTime.Now:O} {ex}{Environment.NewLine}", Encoding.UTF8);
            }
            catch { /* log yazılamazsa sessiz geç */ }
            return 1;
        }
    }
}
