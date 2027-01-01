using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Stemline.Core;

public sealed record ApiCallOptions(int TimeoutSeconds, int MaxAttempts = Chain.MaxAttempts)
{
    public ApiCallOptions Limit(int maxTimeoutSeconds, int maxAttempts) =>
        new(Math.Clamp(TimeoutSeconds, 3, maxTimeoutSeconds), Math.Min(MaxAttempts, maxAttempts));
}

/// <summary>MVSep API'sinin bu uygulamanın kullandığı bölümü.</summary>
public interface IMvsepApi
{
    Task<UserInfo> GetUserAsync(ServerRegion region, string apiKey, ApiCallOptions options, Action<string>? log, CancellationToken ct);
    Task<ConnectionTestResult> TestServerAsync(ServerRegion region, ApiCallOptions options, CancellationToken ct);
    Task<string> CreateSeparationAsync(ServerRegion region, string apiKey, SeparationRequest request, ApiCallOptions options, Action<string>? log, CancellationToken ct);
    Task<SeparationStatus> GetStatusAsync(ServerRegion region, string hash, ApiCallOptions options, CancellationToken ct);
    Task<SeparationStatus> WaitForCompletionAsync(ServerRegion region, string hash, ApiCallOptions options, Action<SeparationStatus> onUpdate, Action<string>? log, CancellationToken ct);
    Task DownloadFileAsync(ServerRegion region, SeparationFile file, string destinationPath, ApiCallOptions options, Action<long, long?>? onProgress, Action<string>? log, CancellationToken ct);
    Task<bool> CancelJobAsync(ServerRegion region, string apiKey, string hash, ApiCallOptions options, Action<string>? log, CancellationToken ct);
}

/// <summary>
/// MVSep istemcisi: her istek için ayrı zaman aşımı, üs kaydırmalı yeniden deneme,
/// Türkçe hata mesajları ve API anahtarını loglardan gizleme.
/// </summary>
public sealed class MvsepApiClient : IMvsepApi
{
    private readonly HttpClient _http;
    private readonly TimeSpan _pollInterval;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public MvsepApiClient(
        HttpClient? httpClient = null,
        TimeSpan? pollInterval = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _http = httpClient ?? new HttpClient(new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(30),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        if (_http.Timeout != Timeout.InfiniteTimeSpan)
            _http.Timeout = Timeout.InfiniteTimeSpan;
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Stemline/1.3 (Windows desktop)");

        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(5);
        _delay = delay ?? ((d, c) => Task.Delay(d, c));
    }

    public Task<UserInfo> GetUserAsync(ServerRegion region, string apiKey, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        var url = $"{region.BaseUrl}/app/user?api_token={Uri.EscapeDataString(apiKey)}";
        return SendWithRetryAsync(
            "GET", region, "/app/user", options, log, ct,
            () => new HttpRequestMessage(HttpMethod.Get, url),
            async (response, token) =>
            {
                using var doc = await ReadJsonAsync(response, token).ConfigureAwait(false);
                var root = doc.RootElement;
                var success = GetBool(root, "success");
                var message = GetNestedString(root, "data.message") ?? GetString(root, "message") ?? "";
                if (!success)
                {
                    if (message.Contains("api", StringComparison.OrdinalIgnoreCase) ||
                        message.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                        message.Contains("key", StringComparison.OrdinalIgnoreCase))
                        throw ApiErrors.Unauthorized(message);
                    throw ApiErrors.Protocol(L.F("ApiUserFailed", message));
                }

                if (!ApiErrors.TryGetPath(root, "data", out var data))
                    throw ApiErrors.Protocol(L.T("ApiUserNoData"));

                return new UserInfo(
                    Name: GetString(data, "name") ?? "",
                    Email: GetString(data, "email") ?? "",
                    PremiumMinutes: GetInt(data, "premium_minutes") ?? 0,
                    PremiumEnabled: GetBool(data, "premium_enabled"));
            },
            logEveryAttempt: false);
    }

    public async Task<ConnectionTestResult> TestServerAsync(ServerRegion region, ApiCallOptions options, CancellationToken ct)
    {
        var testOptions = options.Limit(8, 2);
        var sw = Stopwatch.StartNew();
        try
        {
            await SendWithRetryAsync(
                "GET", region, "/app/algorithms", testOptions, log: null, ct,
                () => new HttpRequestMessage(HttpMethod.Get, $"{region.BaseUrl}/app/algorithms"),
                async (response, token) =>
                {
                    using var doc = await ReadJsonAsync(response, token).ConfigureAwait(false);
                    if (doc.RootElement.ValueKind != JsonValueKind.Array)
                        throw ApiErrors.Protocol(L.T("ApiAlgorithmsNotArray"), transient: true);
                    return doc.RootElement.GetArrayLength();
                },
                logEveryAttempt: false).ConfigureAwait(false);

            sw.Stop();
            return new ConnectionTestResult(region, true, sw.ElapsedMilliseconds, L.T("TestReachable"));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (MvsepApiException ex)
        {
            sw.Stop();
            return new ConnectionTestResult(region, false, sw.ElapsedMilliseconds, ex.UserMessage);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new ConnectionTestResult(region, false, sw.ElapsedMilliseconds, L.F("ApiUnexpected", ex.Message));
        }
    }

    public Task<string> CreateSeparationAsync(ServerRegion region, string apiKey, SeparationRequest request, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        if (!File.Exists(request.InputPath))
            throw ApiErrors.File(L.F("ApiFileNotFound", request.InputPath), request.InputPath);

        var fileName = Path.GetFileName(request.InputPath);
        var safeFileName = fileName.Replace("\"", "'");
        var step = request.Step;
        var logDetails = request.PresetId.HasValue
            ? L.F("ApiLogFile", fileName, $"preset_id={request.PresetId.Value}")
            : L.F("ApiLogFile", fileName, step.ParametersText);

        return SendWithRetryAsync(
            "POST", region, "/separation/create", options, log, ct,
            () =>
            {
                var stream = new FileStream(request.InputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
                var form = new MultipartFormDataContent();
                var audio = new StreamContent(stream, 81920);
                audio.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                form.Add(audio, "audiofile", safeFileName);
                form.Add(new StringContent(apiKey), "api_token");
                if (request.PresetId.HasValue)
                {
                    // MVSep belgelendiği gibi preset_id verilince sep_type, add_opt ve output_format yok sayılır.
                    form.Add(new StringContent(request.PresetId.Value.ToString(CultureInfo.InvariantCulture)), "preset_id");
                }
                else
                {
                    form.Add(new StringContent(step.SepType.ToString(CultureInfo.InvariantCulture)), "sep_type");
                    form.Add(new StringContent(step.OutputFormat.ToString(CultureInfo.InvariantCulture)), "output_format");
                    foreach (var (key, value) in step.AddOptions)
                        form.Add(new StringContent(value), key);
                }
                form.Add(new StringContent("0"), "is_demo");
                return new HttpRequestMessage(HttpMethod.Post, $"{region.BaseUrl}/separation/create") { Content = form };
            },
            async (response, token) =>
            {
                using var doc = await ReadJsonAsync(response, token).ConfigureAwait(false);
                var root = doc.RootElement;
                var success = GetBool(root, "success");
                if (!success)
                {
                    var message = GetNestedString(root, "data.message") ?? GetString(root, "message") ?? L.T("ApiCreateFallback");
                    if (message.Contains("api", StringComparison.OrdinalIgnoreCase) ||
                        message.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                        message.Contains("key", StringComparison.OrdinalIgnoreCase))
                        throw ApiErrors.Unauthorized(message);
                    throw new MvsepApiException(ApiErrorKind.InvalidRequest, L.F("ApiCreateFailed", message), message, isTransient: false);
                }

                var hash = GetNestedString(root, "data.hash");
                if (string.IsNullOrWhiteSpace(hash))
                    throw ApiErrors.Protocol(L.T("ApiCreateNoHash"), transient: true);
                return hash;
            },
            logEveryAttempt: true,
            attemptSuffix: " | " + logDetails);
    }

    public Task<SeparationStatus> GetStatusAsync(ServerRegion region, string hash, ApiCallOptions options, CancellationToken ct)
    {
        var url = $"{region.BaseUrl}/separation/get?hash={Uri.EscapeDataString(hash)}";
        return SendWithRetryAsync(
            "GET", region, "/separation/get", options, log: null, ct,
            () => new HttpRequestMessage(HttpMethod.Get, url),
            async (response, token) =>
            {
                using var doc = await ReadJsonAsync(response, token).ConfigureAwait(false);
                return ParseStatus(doc.RootElement, hash);
            },
            logEveryAttempt: false);
    }

    public async Task<SeparationStatus> WaitForCompletionAsync(ServerRegion region, string hash, ApiCallOptions options, Action<SeparationStatus> onUpdate, Action<string>? log, CancellationToken ct)
    {
        SeparationStatus? last = null;
        var lastLogSignature = "";
        var lastLogAt = DateTime.MinValue;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var status = await GetStatusAsync(region, hash, options, ct).ConfigureAwait(false);
            onUpdate(status);

            var signature = string.Create(CultureInfo.InvariantCulture, $"{status.Status}|{status.CurrentOrder}|{status.FinishedChunks}");
            if (signature != lastLogSignature || (DateTime.UtcNow - lastLogAt).TotalSeconds >= 60)
            {
                log?.Invoke(L.F("ApiStatusLog", status.Status, FormatStatusDetail(status)));
                lastLogSignature = signature;
                lastLogAt = DateTime.UtcNow;
            }

            if (status.IsFinished)
                return status;

            last = status;
            await _delay(_pollInterval, ct).ConfigureAwait(false);
        }
    }

    public async Task DownloadFileAsync(ServerRegion region, SeparationFile file, string destinationPath, ApiCallOptions options, Action<long, long?>? onProgress, Action<string>? log, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(file.Url))
            throw ApiErrors.Protocol(L.T("ApiDownloadEmptyLink"), transient: true);
        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw ApiErrors.Protocol(L.F("ApiDownloadBadLink", file.Url));

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var endpointForLog = $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}";
        try
        {
            await SendWithRetryAsync(
                "GET", region, string.Empty, options, log, ct,
                () => new HttpRequestMessage(HttpMethod.Get, uri),
                async (response, token) =>
                {
                    await using var target = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                    await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                    var buffer = new byte[81920];
                    long total = 0;
                    var contentLength = response.Content.Headers.ContentLength;
                    onProgress?.Invoke(0, contentLength);
                    while (true)
                    {
                        var read = await source.ReadAsync(buffer, token).ConfigureAwait(false);
                        if (read <= 0) break;
                        await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                        total += read;
                        onProgress?.Invoke(total, contentLength);
                    }
                    await target.FlushAsync(token).ConfigureAwait(false);
                    if (total <= 0)
                        throw ApiErrors.Protocol(L.T("ApiDownloadEmptyFile"), transient: true);
                    return total;
                },
                logEveryAttempt: true,
                endpointOverride: endpointForLog).ConfigureAwait(false);
        }
        catch
        {
            TryDelete(destinationPath);
            throw;
        }
    }

    public async Task<bool> CancelJobAsync(ServerRegion region, string apiKey, string hash, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        var cancelOptions = options.Limit(10, 2);
        try
        {
            return await SendWithRetryAsync(
                "POST", region, "/separation/cancel", cancelOptions, log, ct,
                () =>
                {
                    var form = new FormUrlEncodedContent(new Dictionary<string, string>
                    {
                        ["api_token"] = apiKey,
                        ["hash"] = hash,
                    });
                    return new HttpRequestMessage(HttpMethod.Post, $"{region.BaseUrl}/separation/cancel") { Content = form };
                },
                async (response, token) =>
                {
                    using var doc = await ReadJsonAsync(response, token).ConfigureAwait(false);
                    return GetBool(doc.RootElement, "success");
                },
                logEveryAttempt: false).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (MvsepApiException ex)
        {
            log?.Invoke(L.F("ApiCancelFailedLog", ex.UserMessage));
            return false;
        }
    }

    // ---------------------------------------------------------------------
    // Yeniden deneme ve zaman aşımı altyapısı
    // ---------------------------------------------------------------------

    private async Task<T> SendWithRetryAsync<T>(
        string method,
        ServerRegion region,
        string logPath,
        ApiCallOptions options,
        Action<string>? log,
        CancellationToken ct,
        Func<HttpRequestMessage> requestFactory,
        Func<HttpResponseMessage, CancellationToken, Task<T>> readSuccess,
        bool logEveryAttempt,
        string attemptSuffix = "",
        string? endpointOverride = null)
    {
        var timeoutSeconds = Math.Max(1, options.TimeoutSeconds);
        var maxAttempts = Math.Max(1, options.MaxAttempts);
        var endpoint = endpointOverride ?? (logPath.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? logPath : $"{region.BaseUrl}{logPath}");
        MvsepApiException? lastError = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                // Durum sorgusu ve sunucu testi log almadan çağrılır; log verilen her istekte deneme numarası yazılır.
                if (log != null)
                    log(L.F("ApiAttemptLog", method, endpoint, attempt, maxAttempts, attemptSuffix));

                using var request = requestFactory();
                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                    return await readSuccess(response, timeoutCts.Token).ConfigureAwait(false);

                var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
                lastError = ApiErrors.FromHttp(response.StatusCode, body, region.Host, timeoutSeconds);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException(L.T("ApiCancelled"), ct);
            }
            catch (OperationCanceledException ex)
            {
                lastError = ApiErrors.Timeout(region.Host, timeoutSeconds, ex);
            }
            catch (HttpRequestException ex)
            {
                lastError = ApiErrors.Network(region.Host, ex, timeoutSeconds);
            }
            catch (IOException ex)
            {
                lastError = new MvsepApiException(
                    ApiErrorKind.Network,
                    L.F("ApiConnectionLost", region.Host),
                    ex.Message, isTransient: true, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw ApiErrors.File(L.F("ApiFileAccess", ex.Message), ex.ToString(), ex);
            }
            catch (MvsepApiException ex)
            {
                lastError = ex;
            }

            if (lastError is { IsTransient: false })
                throw lastError;

            if (attempt >= maxAttempts)
                break;

            var waitSeconds = Chain.BaseBackoffSeconds * Math.Pow(2, attempt - 1);
            var wait = TimeSpan.FromSeconds(waitSeconds);
            log?.Invoke(L.F("ApiRetryLog", lastError!.UserMessage, waitSeconds.ToString("0")));
            await _delay(wait, ct).ConfigureAwait(false);
        }

        throw lastError ?? ApiErrors.Protocol(L.T("ApiRequestIncomplete"));
    }

    private static SeparationStatus ParseStatus(JsonElement root, string requestedHash)
    {
        var success = GetBool(root, "success");
        var status = (GetString(root, "status") ?? "").Trim().ToLowerInvariant();
        JsonElement data = default;
        var hasData = ApiErrors.TryGetPath(root, "data", out data);
        var message = hasData ? (GetString(data, "message") ?? "") : "";

        if (status == "not_found" || (!success && status.Length == 0))
            throw new MvsepApiException(ApiErrorKind.NotFound, L.T("ApiJobNotFound"), $"hash={requestedHash}; {message}", isTransient: false);

        if (!success && status != "failed")
            throw ApiErrors.Protocol(L.F("ApiStatusFailed", message));

        var files = new List<SeparationFile>();
        if (hasData && data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in filesEl.EnumerateArray())
            {
                if (f.ValueKind != JsonValueKind.Object) continue;
                var url = GetString(f, "url") ?? "";
                var download = GetString(f, "download") ?? "";
                var type = GetString(f, "type") ?? GetString(f, "stem") ?? GetString(f, "name") ?? "";
                if (download.Length == 0 && Uri.TryCreate(url, UriKind.Absolute, out var u))
                    download = Path.GetFileName(u.LocalPath);
                if (url.Length == 0) continue;
                files.Add(new SeparationFile(type, url, download, GetString(f, "size") ?? ""));
            }
        }

        return new SeparationStatus
        {
            Hash = GetString(root, "hash") ?? (hasData ? GetString(data, "hash") : null) ?? requestedHash,
            Status = status,
            Message = message,
            QueueCount = hasData ? GetInt(data, "queue_count") : null,
            CurrentOrder = hasData ? GetInt(data, "current_order") : null,
            FinishedChunks = hasData ? GetInt(data, "finished_chunks") : null,
            AllChunks = hasData ? GetInt(data, "all_chunks") : null,
            Files = files,
        };
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            var preview = text.Length > 160 ? text[..160] + "…" : text;
            throw ApiErrors.Protocol(L.F("ApiNotJson", preview), transient: true, inner: ex);
        }
    }

    private static string FormatStatusDetail(SeparationStatus s) => s.Status switch
    {
        "waiting" when s.CurrentOrder.HasValue => L.F("ApiStatusWaitingDetail", s.CurrentOrder.Value),
        "distributing" when s.FinishedChunks.HasValue && s.AllChunks.HasValue => L.F("ApiStatusChunksDetail", s.FinishedChunks.Value, s.AllChunks.Value),
        _ => "",
    };

    private static string? GetNestedString(JsonElement root, string path) =>
        ApiErrors.TryGetPath(root, path, out var el) ? AsString(el) : null;

    private static string? GetString(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var el) ? AsString(el) : null;

    private static string? AsString(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString(),
        JsonValueKind.Number => el.GetRawText(),
        _ => null,
    };

    private static int? GetInt(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var el)) return null;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n)) return n;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        return null;
    }

    private static bool GetBool(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var el)) return false;
        return el.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.Number => el.TryGetInt32(out var n) && n != 0,
            JsonValueKind.String => el.GetString() is "1" or "true" or "True" or "TRUE",
            _ => false,
        };
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* geçici dosya temizlenemedi; sonraki deneme üzerine yazacak */ }
    }
}
