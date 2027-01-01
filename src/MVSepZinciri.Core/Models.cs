namespace MVSepZinciri.Core;

/// <summary>MVSep'in güncel API dokümanındaki bölgesel uç noktalar.</summary>
public sealed record ServerRegion(string Id, string Name, string BaseUrl, bool Deprecated = false)
{
    public string Host => new Uri(BaseUrl).Host;
    public string ShortName => Name.Split('(')[0].Trim();

    public static IReadOnlyList<ServerRegion> All { get; } =
    [
        new("global", "Global (otomatik yönlendirme)", "https://mvsep.com/api"),
        new("de", "Almanya (de)", "https://de.mvsep.com/api"),
        new("de2", "Almanya 2 (de2)", "https://de2.mvsep.com/api"),
        new("sg", "Singapur (sg)", "https://sg.mvsep.com/api"),
        new("hk", "Hong Kong (hk) · kullanımdan kalktı", "https://hk.mvsep.com/api", true),
    ];

    public static ServerRegion Get(string? id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}

/// <summary>Zincirin sabitleri. Model kimlikleri MVSep /api/app/algorithms çıktısıyla doğrulandı.</summary>
public static class Chain
{
    public const int OutputFormatWav16 = 1; // 1 = wav (16-bit). 2 = FLAC 16-bit!
    public const int MaxAttempts = 4;       // 1 ilk deneme + 3 yeniden deneme
    public const int BaseBackoffSeconds = 2;

    public static readonly IReadOnlyList<ChainStep> Steps =
    [
        new(
            Id: "demucs",
            Title: "Demucs4 HT",
            Verb: "ayır",
            SepType: 20,
            AddOptions: new Dictionary<string, string> { ["add_opt1"] = "0" },
            ModelLabel: "htdemucs_ft (yüksek kalite)",
            StageFile: "demucs-vocals.wav"),
        new(
            Id: "deeffect",
            Title: "DeEffect",
            Verb: "efektleri sil",
            SepType: 138,
            AddOptions: new Dictionary<string, string>(),
            ModelLabel: "DeEffect vocals by gilliaan",
            StageFile: "deeffect-vocals.wav"),
        new(
            Id: "clean",
            Title: "Clean Vocals",
            Verb: "temizle",
            SepType: 47,
            AddOptions: new Dictionary<string, string> { ["add_opt1"] = "0" },
            ModelLabel: "DeNoise by aufr33 and gabox (aufr33 Standard)",
            StageFile: "clean-vocals.wav"),
    ];

    public static readonly string[] SupportedExtensions =
    [
        ".mp3", ".wav", ".flac", ".ogg", ".webm", ".m4a", ".aac", ".mp4", ".mp4a",
    ];

    public static bool IsSupportedAudio(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}

public sealed record ChainStep(
    string Id,
    string Title,
    string Verb,
    int SepType,
    IReadOnlyDictionary<string, string> AddOptions,
    string ModelLabel,
    string StageFile)
{
    public string ParametersText
    {
        get
        {
            var parts = new List<string> { $"sep_type={SepType}", $"output_format={Chain.OutputFormatWav16}" };
            parts.AddRange(AddOptions.Select(kv => $"{kv.Key}={kv.Value}"));
            return string.Join(", ", parts);
        }
    }
}

public sealed class StageCheckpoint
{
    public string Id { get; set; } = "";
    public StageRunState State { get; set; } = StageRunState.Pending;
    public string? Hash { get; set; }
    public string? OutputFile { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string? LastError { get; set; }
}

public sealed class SongCheckpoint
{
    public string InputPath { get; set; } = "";
    public long FileSize { get; set; }
    public long LastWriteUtcTicks { get; set; }
    public List<StageCheckpoint> Stages { get; set; } = [];
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public static SongCheckpoint Create(string inputPath)
    {
        var info = new FileInfo(inputPath);
        return new SongCheckpoint
        {
            InputPath = info.FullName,
            FileSize = info.Length,
            LastWriteUtcTicks = info.LastWriteTimeUtc.Ticks,
            Stages = Chain.Steps.Select(s => new StageCheckpoint { Id = s.Id }).ToList(),
        };
    }

    public void EnsureStages()
    {
        foreach (var step in Chain.Steps)
        {
            if (Stages.All(s => s.Id != step.Id))
                Stages.Add(new StageCheckpoint { Id = step.Id });
        }
    }

    public StageCheckpoint Stage(string id) => Stages.First(s => s.Id == id);

    public bool MatchesSource(FileInfo info) =>
        string.Equals(InputPath, info.FullName, StringComparison.OrdinalIgnoreCase) &&
        FileSize == info.Length &&
        LastWriteUtcTicks == info.LastWriteTimeUtc.Ticks;
}

public enum SongRunState
{
    Waiting,
    Running,
    Done,
    Error,
    Cancelled,
}

public enum StageRunState
{
    Pending,
    Running,
    Done,
    Failed,
}

public sealed record SeparationRequest(string InputPath, ChainStep Step);

public sealed record SeparationFile(string Type, string Url, string Download, string Size = "")
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Type) ? Download : Type;
}

public sealed class SeparationStatus
{
    public string Hash { get; init; } = "";
    public string Status { get; init; } = "";
    public string Message { get; init; } = "";
    public int? QueueCount { get; init; }
    public int? CurrentOrder { get; init; }
    public int? FinishedChunks { get; init; }
    public int? AllChunks { get; init; }
    public List<SeparationFile> Files { get; init; } = [];

    public bool IsDone => string.Equals(Status, "done", StringComparison.OrdinalIgnoreCase);
    public bool IsFailed => string.Equals(Status, "failed", StringComparison.OrdinalIgnoreCase);
    public bool IsFinished => IsDone || IsFailed || string.Equals(Status, "not_found", StringComparison.OrdinalIgnoreCase);
    public bool IsActive => !IsFinished;
}

public sealed record UserInfo(string Name, string Email, int PremiumMinutes, bool PremiumEnabled);

public sealed record ConnectionTestResult(
    ServerRegion Region,
    bool Reachable,
    long LatencyMs,
    string Message)
{
    public string LatencyText => Reachable ? $"{LatencyMs} ms" : "—";
}

public sealed record PipelineProgress(
    int StageIndex,
    StageRunState StageState,
    string Message,
    double StageFraction,
    double OverallFraction);

public sealed record PipelineResult(
    bool Success,
    string? VocalPath,
    string? InstrumentalPath,
    string? FailedStageId,
    string? ErrorMessage)
{
    public static PipelineResult Completed(string vocalPath, string instrumentalPath) =>
        new(true, vocalPath, instrumentalPath, null, null);
}

public sealed class PipelineStageException : Exception
{
    public string StageId { get; }
    public string StageTitle { get; }
    public bool CanResume { get; }

    public PipelineStageException(string stageId, string stageTitle, string message, bool canResume, Exception? inner = null)
        : base(message, inner)
    {
        StageId = stageId;
        StageTitle = stageTitle;
        CanResume = canResume;
    }
}
