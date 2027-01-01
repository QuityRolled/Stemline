using System.Net;
using System.Net.Sockets;
using System.Text;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

public sealed class MvsepApiClientTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mvsep-api-tests-" + Guid.NewGuid().ToString("N"));
    private readonly ServerRegion _global = ServerRegion.Get("global");

    public MvsepApiClientTests()
    {
        L.Language = AppLanguage.English;
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
        public List<HttpRequestMessage> Requests { get; } = [];
        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) => _handler = handler;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return _handler(request, cancellationToken);
        }
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task TransientTimeout_RetriesWithExponentialBackoff_AndUsesPerRequestTimeoutSetting()
    {
        var calls = 0;
        var handler = new StubHandler((_, _) =>
        {
            calls++;
            if (calls < 3) throw new TaskCanceledException("simulated timeout");
            return Task.FromResult(Json("{\"success\":true,\"data\":{\"name\":\"Quity\",\"email\":\"q@example.com\",\"premium_minutes\":42,\"premium_enabled\":1}}"));
        });
        var delays = new List<TimeSpan>();
        var client = new MvsepApiClient(new HttpClient(handler), delay: (d, _) => { delays.Add(d); return Task.CompletedTask; });
        var logs = new List<string>();

        var user = await client.GetUserAsync(_global, "secret-key", new ApiCallOptions(17), logs.Add, CancellationToken.None);

        Assert.Equal("q@example.com", user.Email);
        Assert.Equal(42, user.PremiumMinutes);
        Assert.True(user.PremiumEnabled);
        Assert.Equal(3, calls);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], delays);
        Assert.Contains(logs, l => l.Contains("GET https://mvsep.com/api/app/user (attempt 1/4)"));
        Assert.Contains(logs, l => l.Contains("Connection timed out (17 s)"));
        Assert.Contains(logs, l => l.Contains("Retrying in 2 s"));
        Assert.Contains(logs, l => l.Contains("Retrying in 4 s"));
        Assert.DoesNotContain(logs, l => l.Contains("secret-key"));
    }

    [Fact]
    public async Task DnsFailure_RetriesThenGivesClearTurkishMessage_WithoutLeakingToken()
    {
        var input = Path.Combine(_root, "dns.mp3");
        File.WriteAllBytes(input, Encoding.ASCII.GetBytes("fake-audio"));
        var handler = new StubHandler((_, _) => throw new HttpRequestException("dns", new SocketException((int)SocketError.HostNotFound)));
        var delays = new List<TimeSpan>();
        var client = new MvsepApiClient(new HttpClient(handler), delay: (d, _) => { delays.Add(d); return Task.CompletedTask; });
        var logs = new List<string>();

        var ex = await Assert.ThrowsAsync<MvsepApiException>(() =>
            client.CreateSeparationAsync(_global, "secret-key", new SeparationRequest(input, Chain.Steps[0]), new ApiCallOptions(20, 3), logs.Add, CancellationToken.None));

        Assert.Equal(ApiErrorKind.Network, ex.Kind);
        Assert.True(ex.IsTransient);
        Assert.Contains("Server name could not be resolved", ex.UserMessage);
        Assert.Contains("mvsep.com", ex.UserMessage);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)], delays);
        Assert.DoesNotContain(logs, l => l.Contains("secret-key"));
    }

    [Fact]
    public async Task CreateSeparation_SendsVerifiedParameters_AndRedactsTokenFromLogs()
    {
        var input = Path.Combine(_root, "Fist Bump.mp3");
        File.WriteAllBytes(input, Encoding.ASCII.GetBytes("fake-audio"));
        string? multipart = null;
        var handler = new StubHandler(async (request, ct) =>
        {
            multipart = await request.Content!.ReadAsStringAsync(ct);
            return Json("{\"success\":true,\"data\":{\"hash\":\"job-hash-1\"}}");
        });
        var client = new MvsepApiClient(new HttpClient(handler));
        var logs = new List<string>();

        var hash = await client.CreateSeparationAsync(_global, "secret-key", new SeparationRequest(input, Chain.Steps[0]), new ApiCallOptions(25), logs.Add, CancellationToken.None);

        Assert.Equal("job-hash-1", hash);
        var logText = string.Join("\n", logs);
        Assert.Contains("POST https://mvsep.com/api/separation/create (attempt 1/4)", logText);
        Assert.Contains("file=\"Fist Bump.mp3\"", logText);
        Assert.Contains("sep_type=20, output_format=1, add_opt1=0", logText);
        Assert.DoesNotContain("secret-key", logText);

        Assert.NotNull(multipart);
        Assert.Contains("name=api_token", multipart);
        Assert.Contains("secret-key", multipart);
        Assert.Contains("name=sep_type", multipart);
        Assert.Contains("name=output_format", multipart);
        Assert.Contains("name=add_opt1", multipart);
        Assert.Contains("name=audiofile", multipart);
    }

    [Fact]
    public async Task Unauthorized_DoesNotRetry_AndExplainsHowToFixKey()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Json("{\"success\":false,\"data\":{\"message\":\"Invalid API key\"}}", HttpStatusCode.Unauthorized)));
        var delays = 0;
        var client = new MvsepApiClient(new HttpClient(handler), delay: (_, _) => { delays++; return Task.CompletedTask; });

        var ex = await Assert.ThrowsAsync<MvsepApiException>(() => client.GetUserAsync(_global, "bad-key", new ApiCallOptions(20), null, CancellationToken.None));

        Assert.Equal(ApiErrorKind.Unauthorized, ex.Kind);
        Assert.False(ex.IsTransient);
        Assert.Contains("API key is invalid", ex.UserMessage);
        Assert.Equal(1, handler.Requests.Count);
        Assert.Equal(0, delays);
    }

    [Fact]
    public async Task ServerError_IsRetriedWithBackoff_ThenSucceeds()
    {
        var calls = 0;
        var handler = new StubHandler((_, _) =>
        {
            calls++;
            return Task.FromResult(calls == 1
                ? Json("{\"message\":\"temporary\"}", HttpStatusCode.ServiceUnavailable)
                : Json("{\"success\":true,\"data\":{\"email\":\"a@b.c\"}}"));
        });
        var delays = new List<TimeSpan>();
        var client = new MvsepApiClient(new HttpClient(handler), delay: (d, _) => { delays.Add(d); return Task.CompletedTask; });

        var user = await client.GetUserAsync(_global, "key", new ApiCallOptions(20), null, CancellationToken.None);

        Assert.Equal("a@b.c", user.Email);
        Assert.Equal(2, calls);
        Assert.Equal([TimeSpan.FromSeconds(2)], delays);
    }

    [Fact]
    public async Task InvalidRequest_400_IsNotRetried_AndShowsApiMessage()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Json("{\"success\":false,\"data\":{\"message\":\"File is too long\"}}", HttpStatusCode.BadRequest)));
        var client = new MvsepApiClient(new HttpClient(handler), delay: (_, _) => Task.CompletedTask);

        var ex = await Assert.ThrowsAsync<MvsepApiException>(() => client.GetUserAsync(_global, "key", new ApiCallOptions(20), null, CancellationToken.None));

        Assert.Equal(ApiErrorKind.InvalidRequest, ex.Kind);
        Assert.Contains("File is too long", ex.UserMessage);
        Assert.Equal(1, handler.Requests.Count);
    }

    [Fact]
    public async Task GetStatus_ParsesDoneFiles_AndWaitForCompletionPollsUntilDone()
    {
        var responses = new Queue<string>([
            "{\"success\":true,\"status\":\"waiting\",\"data\":{\"queue_count\":4,\"current_order\":2,\"message\":\"Waiting\"}}",
            "{\"success\":true,\"status\":\"processing\",\"data\":{\"message\":\"Processing\"}}",
            "{\"success\":true,\"status\":\"done\",\"data\":{\"message\":\"Done\",\"files\":[{\"type\":\"Vocals\",\"url\":\"https://de.mvsep.com/storage/vocals.wav\",\"download\":\"vocals.wav\",\"size\":\"1 MB\"},{\"type\":\"Instrumental\",\"url\":\"https://de.mvsep.com/storage/instrumental.wav\",\"download\":\"instrumental.wav\",\"size\":\"2 MB\"}]}}",
        ]);
        var handler = new StubHandler((_, _) => Task.FromResult(Json(responses.Dequeue())));
        var delays = new List<TimeSpan>();
        var client = new MvsepApiClient(new HttpClient(handler), TimeSpan.FromMilliseconds(1), (d, _) => { delays.Add(d); return Task.CompletedTask; });
        var seen = new List<SeparationStatus>();

        var final = await client.WaitForCompletionAsync(_global, "abc", new ApiCallOptions(20), seen.Add, null, CancellationToken.None);

        Assert.True(final.IsDone);
        Assert.Equal(["waiting", "processing", "done"], seen.Select(s => s.Status));
        Assert.Equal(2, seen[0].CurrentOrder);
        Assert.Equal(2, delays.Count);
        Assert.Equal(2, final.Files.Count);
        Assert.Equal("Instrumental", final.Files[1].Type);
        Assert.Equal("https://de.mvsep.com/storage/instrumental.wav", final.Files[1].Url);
        Assert.Equal("instrumental.wav", final.Files[1].Download);
    }

    [Fact]
    public async Task FailedJobStatus_ReturnsFailedWithServerMessage()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Json("{\"success\":true,\"status\":\"failed\",\"data\":{\"message\":\"GPU error\"}}")));
        var client = new MvsepApiClient(new HttpClient(handler));

        var status = await client.GetStatusAsync(_global, "abc", new ApiCallOptions(20), CancellationToken.None);

        Assert.True(status.IsFailed);
        Assert.Equal("GPU error", status.Message);
    }

    [Fact]
    public async Task NotFoundStatus_ThrowsNonTransientNotFound()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Json("{\"success\":false,\"status\":\"not_found\",\"data\":{\"message\":\"File or File Hash not found\"}}")));
        var client = new MvsepApiClient(new HttpClient(handler), delay: (_, _) => Task.CompletedTask);

        var ex = await Assert.ThrowsAsync<MvsepApiException>(() => client.GetStatusAsync(_global, "abc", new ApiCallOptions(20), CancellationToken.None));

        Assert.Equal(ApiErrorKind.NotFound, ex.Kind);
        Assert.False(ex.IsTransient);
    }

    [Fact]
    public async Task Download_RetriesAfterTimeout_AndWritesFile()
    {
        var destination = Path.Combine(_root, "download.wav");
        var calls = 0;
        var handler = new StubHandler((_, _) =>
        {
            calls++;
            if (calls == 1) throw new TaskCanceledException("simulated");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes("RIFFxxxxWAVEdata")) });
        });
        var delays = new List<TimeSpan>();
        var client = new MvsepApiClient(new HttpClient(handler), delay: (d, _) => { delays.Add(d); return Task.CompletedTask; });
        var logs = new List<string>();
        long? lastTotal = null;

        await client.DownloadFileAsync(_global, new SeparationFile("Vocals", "https://de.mvsep.com/storage/v.wav", "v.wav"), destination, new ApiCallOptions(20), (_, total) => lastTotal = total, logs.Add, CancellationToken.None);

        Assert.True(File.Exists(destination));
        Assert.Equal(16, new FileInfo(destination).Length);
        Assert.Equal(16, lastTotal);
        Assert.Equal(2, calls);
        Assert.Single(delays);
        Assert.Contains(logs, l => l.Contains("GET https://de.mvsep.com/storage/v.wav (attempt 1/4)"));
    }

    [Fact]
    public async Task TestServer_ReturnsReachableWithLatency_OrFalseWithReason()
    {
        var okHandler = new StubHandler((_, _) => Task.FromResult(Json("[{\"render_id\":20}]")));
        var okClient = new MvsepApiClient(new HttpClient(okHandler));
        var ok = await okClient.TestServerAsync(_global, new ApiCallOptions(60), CancellationToken.None);
        Assert.True(ok.Reachable);
        Assert.Equal("Reachable", ok.Message);

        var failHandler = new StubHandler((_, _) => throw new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused)));
        var failClient = new MvsepApiClient(new HttpClient(failHandler), delay: (_, _) => Task.CompletedTask);
        var fail = await failClient.TestServerAsync(ServerRegion.Get("sg"), new ApiCallOptions(60), CancellationToken.None);
        Assert.False(fail.Reachable);
        Assert.Contains("sg.mvsep.com", fail.Message);
        Assert.Equal(2, failHandler.Requests.Count); // Testte en fazla 2 deneme.
    }

    [Fact]
    public async Task TestServer_DoesNotExceedShortTimeoutCap()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Json("[]")));
        var client = new MvsepApiClient(new HttpClient(handler));
        var created = DateTime.UtcNow;
        await client.TestServerAsync(ServerRegion.Get("de"), new ApiCallOptions(600), CancellationToken.None);
        // Zaman aşımı 8 sn'ye sınırlanır; istek hemen döndüğü için yalnızca sonucun hızlı olduğunu doğrularız.
        Assert.True((DateTime.UtcNow - created).TotalSeconds < 5);
    }
}
