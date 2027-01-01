using System.Text;
using Stemline.Core;

namespace Stemline.Core.Tests;

/// <summary>Testler için gerçek ağa çıkmayan, MVSep iş akışını taklit eden sahte API.</summary>
public sealed class FakeMvsepApi : IMvsepApi
{
    public List<SeparationRequest> CreatedRequests { get; } = [];
    public HashSet<int> FailCreateForSepTypes { get; } = [];
    public HashSet<int> HangForSepTypes { get; } = [];
    public HashSet<int> CorruptDownloadOnceForSepTypes { get; } = [];
    public HashSet<int> FailStatusOnceForSepTypes { get; } = [];
    public HashSet<string> RejectCancelHashes { get; } = [];
    public ApiCallOptions? LastCallOptions { get; private set; }
    public int CancelCalls { get; private set; }
    public string? CanceledHash { get; private set; }
    public Action<string>? OnStatusPolled { get; set; }

    /// <summary>Graf/ensemble testleri için marker metni yerine gerçek 16-bit PCM WAV üretir.</summary>
    public bool PcmAudio { get; set; }

    private readonly Dictionary<string, FakeJob> _jobs = new();
    private int _nextJobId;

    public int CreatedCount(int sepType) => CreatedRequests.Count(r => r.Step.SepType == sepType);

    public string HashFor(int sepType, int index = 0) =>
        _jobs.Values.Where(j => j.SepType == sepType).OrderBy(j => j.JobId).ElementAt(index).Hash;

    public Task<UserInfo> GetUserAsync(ServerRegion region, string apiKey, ApiCallOptions options, Action<string>? log, CancellationToken ct) =>
        Task.FromResult(new UserInfo("Test", "test@example.com", 120, true));

    public async Task<ConnectionTestResult> TestServerAsync(ServerRegion region, ApiCallOptions options, CancellationToken ct)
    {
        await Task.Delay(5, ct);
        return new ConnectionTestResult(region, true, 5, "Erişilebilir");
    }

    public Task<string> CreateSeparationAsync(ServerRegion region, string apiKey, SeparationRequest request, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        LastCallOptions = options;
        CreatedRequests.Add(request);
        if (FailCreateForSepTypes.Contains(request.Step.SepType))
            throw new MvsepApiException(ApiErrorKind.Network, "Sunucuya bağlanılamadı (test). İnternet bağlantınızı kontrol edin.", "fake network", isTransient: true);

        var jobId = ++_nextJobId;
        var hash = $"hash-{jobId}-{request.Step.Id}";
        var job = new FakeJob
        {
            JobId = jobId,
            Hash = hash,
            SepType = request.Step.SepType,
            PresetId = request.PresetId,
            OutputFormat = request.Step.OutputFormat,
            InputPath = request.InputPath,
            Plan = HangForSepTypes.Contains(request.Step.SepType) ? ["waiting", "processing"] : ["waiting", "processing", "done"],
        };
        _jobs[hash] = job;
        return Task.FromResult(hash);
    }

    public Task<SeparationStatus> GetStatusAsync(ServerRegion region, string hash, ApiCallOptions options, CancellationToken ct)
    {
        if (!_jobs.TryGetValue(hash, out var job))
            throw new MvsepApiException(ApiErrorKind.NotFound, "MVSep işi bulunamadı (test).", "fake not found", isTransient: false);

        OnStatusPolled?.Invoke(hash);

        if (FailStatusOnceForSepTypes.Remove(job.SepType))
            throw new MvsepApiException(ApiErrorKind.Network, "Sunucuya bağlanılamadı (test). İnternet bağlantınızı kontrol edin.", "fake poll network", isTransient: true);

        string status;
        if (job.Index < job.Plan.Length)
            status = job.Plan[job.Index];
        else
            status = job.Plan.Length > 0 && job.Plan[^1] == "failed" ? "failed" : "done";
        job.Index++;
        if (HangForSepTypes.Contains(job.SepType) && status == "done")
            status = "processing";

        var result = new SeparationStatus
        {
            Hash = hash,
            Status = status,
            Message = job.Message,
            QueueCount = status == "waiting" ? 2 : null,
            CurrentOrder = status == "waiting" ? 1 : null,
        };

        if (status == "done")
        {
            var ext = job.OutputFormat == 2 ? ".flac" : ".wav";
            foreach (var type in TypesFor(job.SepType, job.PresetId))
                result.Files.Add(new SeparationFile(type, $"https://files.test/{hash}/{Uri.EscapeDataString(type)}{ext}", $"{hash}_{type.Replace(' ', '_')}{ext}", "1 KB"));
        }

        return Task.FromResult(result);
    }

    public async Task<SeparationStatus> WaitForCompletionAsync(ServerRegion region, string hash, ApiCallOptions options, Action<SeparationStatus> onUpdate, Action<string>? log, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var status = await GetStatusAsync(region, hash, options, ct);
            onUpdate(status);
            if (status.IsFinished) return status;
            await Task.Delay(8, ct);
        }
    }

    public async Task DownloadFileAsync(ServerRegion region, SeparationFile file, string destinationPath, ApiCallOptions options, Action<long, long?>? onProgress, Action<string>? log, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        var type = Uri.UnescapeDataString(new Uri(file.Url).Segments[^1]);
        var isFlac = type.EndsWith(".flac", StringComparison.OrdinalIgnoreCase);
        type = type.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? type[..^4] : isFlac ? type[..^5] : type;
        var sepType = SepTypeFromHash(file.Url);
        byte[] bytes;
        if (CorruptDownloadOnceForSepTypes.Remove(sepType))
        {
            bytes = Encoding.ASCII.GetBytes("this-is-not-a-valid-audio-file");
        }
        else
        {
            var marker = Marker(sepType, type);
            bytes = isFlac ? MakeFlac(marker) : PcmAudio ? MakePcmWav(SampleValue(sepType, type)) : MakeWav(marker);
        }

        onProgress?.Invoke(0, bytes.Length);
        await Task.Delay(4, ct);
        await File.WriteAllBytesAsync(destinationPath, bytes, ct);
        onProgress?.Invoke(bytes.Length, bytes.Length);
    }

    public Task<bool> CancelJobAsync(ServerRegion region, string apiKey, string hash, ApiCallOptions options, Action<string>? log, CancellationToken ct)
    {
        CancelCalls++;
        CanceledHash = hash;
        if (!_jobs.TryGetValue(hash, out var job))
            return Task.FromResult(false);
        if (RejectCancelHashes.Contains(hash))
            return Task.FromResult(false);

        job.Plan = ["failed"];
        job.Index = 0;
        job.Message = "Cancelled by user";
        return Task.FromResult(true);
    }

    public static byte[] MakeWav(string marker)
    {
        var payload = Encoding.ASCII.GetBytes(marker);
        var bytes = new byte[44 + payload.Length];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        BitConverter.GetBytes(bytes.Length - 8).CopyTo(bytes, 4);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(bytes, 8);
        BitConverter.GetBytes(16).CopyTo(bytes, 16);
        BitConverter.GetBytes((short)1).CopyTo(bytes, 20);
        BitConverter.GetBytes((short)1).CopyTo(bytes, 22);
        BitConverter.GetBytes(44100).CopyTo(bytes, 24);
        BitConverter.GetBytes(88200).CopyTo(bytes, 28);
        BitConverter.GetBytes((short)2).CopyTo(bytes, 32);
        BitConverter.GetBytes((short)16).CopyTo(bytes, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(bytes, 36);
        BitConverter.GetBytes(payload.Length).CopyTo(bytes, 40);
        payload.CopyTo(bytes, 44);
        return bytes;
    }

    /// <summary>Ensemble testleri için sabit örnek değeri: sepType*100 + tür kodu (Vocals=1, Instrumental/Other=2).</summary>
    public static short SampleValue(int sepType, string type)
    {
        var t = type.Trim().ToLowerInvariant();
        var code = t switch
        {
            "vocals" or "vocal" => 1,
            "instrumental" or "instrum" or "other" => 2,
            _ => 3,
        };
        return (short)(sepType * 100 + code);
    }

    public static byte[] MakePcmWav(short value, int frames = 10, int sampleRate = 44100, short channels = 1)
    {
        var dataBytes = frames * channels * 2;
        var bytes = new byte[44 + dataBytes];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(bytes, 0);
        BitConverter.GetBytes(bytes.Length - 8).CopyTo(bytes, 4);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(bytes, 8);
        BitConverter.GetBytes(16).CopyTo(bytes, 16);
        BitConverter.GetBytes((short)1).CopyTo(bytes, 20);
        BitConverter.GetBytes(channels).CopyTo(bytes, 22);
        BitConverter.GetBytes(sampleRate).CopyTo(bytes, 24);
        BitConverter.GetBytes(sampleRate * channels * 2).CopyTo(bytes, 28);
        BitConverter.GetBytes((short)(channels * 2)).CopyTo(bytes, 32);
        BitConverter.GetBytes((short)16).CopyTo(bytes, 34);
        Encoding.ASCII.GetBytes("data").CopyTo(bytes, 36);
        BitConverter.GetBytes(dataBytes).CopyTo(bytes, 40);
        for (var i = 0; i < frames * channels; i++)
            BitConverter.GetBytes(value).CopyTo(bytes, 44 + i * 2);
        return bytes;
    }

    public static byte[] MakeFlac(string marker)
    {
        var payload = Encoding.ASCII.GetBytes(marker);
        var bytes = new byte[42 + payload.Length];
        Encoding.ASCII.GetBytes("fLaC").CopyTo(bytes, 0);
        bytes[4] = 0;
        bytes[7] = 22;
        Encoding.ASCII.GetBytes("STREAMINFO-PLACEHOLDER").CopyTo(bytes, 8);
        Encoding.ASCII.GetBytes("DATA").CopyTo(bytes, 26);
        BitConverter.GetBytes(payload.Length).CopyTo(bytes, 30);
        payload.CopyTo(bytes, 42);
        return bytes;
    }

    public static string Marker(int sepType, string type) => sepType switch
    {
        20 when type.Equals("Vocals", StringComparison.OrdinalIgnoreCase) => "DEMUCS-VOCALS",
        20 when type.Equals("Instrumental", StringComparison.OrdinalIgnoreCase) => "DEMUCS-INSTRUMENTAL",
        138 when type.Contains("Dry", StringComparison.OrdinalIgnoreCase) => "DEEFFECT-DRY-VOCALS",
        47 when type.Contains("Clean", StringComparison.OrdinalIgnoreCase) => "CLEAN-VOCALS",
        _ => $"OTHER-{sepType}-{type}",
    };

    private int SepTypeFromHash(string url)
    {
        var hash = new Uri(url).Segments[1].TrimEnd('/');
        foreach (var job in _jobs.Values)
            if (job.Hash == hash) return job.SepType;
        return -1;
    }

    private static string[] TypesFor(int sepType, int? presetId) => presetId.HasValue
        ? ["Vocal", "Instrumental"]
        : sepType switch
    {
        20 => ["Vocals", "Instrumental", "Drums", "Bass", "Other"],
        40 => ["Vocals", "Instrumental"],
        46 => ["Vocals", "Other"],
        48 => ["Vocals", "Other"],
        138 => ["Other", "Dry vocals"],
        47 => ["Other", "Clean (dry)"],
        _ => ["Other"],
    };

    private sealed class FakeJob
    {
        public int JobId { get; init; }
        public string Hash { get; init; } = "";
        public int SepType { get; init; }
        public int? PresetId { get; init; }
        public int OutputFormat { get; init; }
        public string InputPath { get; init; } = "";
        public string[] Plan { get; set; } = [];
        public int Index { get; set; }
        public string Message { get; set; } = "ok";
    }
}
