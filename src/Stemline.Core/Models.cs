namespace Stemline.Core;

/// <summary>MVSep'in güncel API dokümanındaki bölgesel uç noktalar.</summary>
public sealed class ServerRegion
{
    public ServerRegion(string id, string baseUrl, bool deprecated = false)
    {
        Id = id;
        BaseUrl = baseUrl;
        Deprecated = deprecated;
    }

    public string Id { get; }
    public string BaseUrl { get; }
    public bool Deprecated { get; }
    public string Host => new Uri(BaseUrl).Host;
    public string Name => L.T("Region." + Id);
    public string ShortName => L.T("RegionShort." + Id);
    public string IdValue => Id;

    public static IReadOnlyList<ServerRegion> All { get; } =
    [
        new("global", "https://mvsep.com/api"),
        new("de", "https://de.mvsep.com/api"),
        new("de2", "https://de2.mvsep.com/api"),
        new("sg", "https://sg.mvsep.com/api"),
        new("hk", "https://hk.mvsep.com/api", true),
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
            SepType: 20,
            AddOptions: new Dictionary<string, string> { ["add_opt1"] = "0" },
            ModelLabel: "htdemucs_ft (high quality)",
            StageFile: "demucs-vocals.wav"),
        new(
            Id: "deeffect",
            Title: "DeEffect",
            SepType: 138,
            AddOptions: new Dictionary<string, string>(),
            ModelLabel: "DeEffect vocals by gilliaan",
            StageFile: "deeffect-vocals.wav"),
        new(
            Id: "clean",
            Title: "Clean Vocals",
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
    int SepType,
    IReadOnlyDictionary<string, string> AddOptions,
    string ModelLabel,
    string StageFile,
    int OutputFormat = Chain.OutputFormatWav16)
{
    public string Verb => L.T("StepVerb." + Id);

    public string OutputExtension => OutputFormat == 2 ? ".flac" : ".wav";

    public string ParametersText
    {
        get
        {
            var parts = new List<string> { $"sep_type={SepType}", $"output_format={OutputFormat}" };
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

    /// <summary>Bu işi üreten preset'in imzası; preset değişirse ara çıktılar sıfırlanır.</summary>
    public string PresetSignature { get; set; } = "";

    /// <summary>Şarkının kendi çıktı klasörü.</summary>
    public string SongFolder { get; set; } = "";

    /// <summary>MVSep preset_id ile çalıştırılan işler için tek aşamalı kayıt.</summary>
    public List<StageCheckpoint> Stages { get; set; } = [];

    /// <summary>Graf presetlerinde düğüm çıkışları: "düğümId:port" → dosya yolu.</summary>
    public Dictionary<string, string> GraphOutputs { get; set; } = [];

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public static SongCheckpoint Create(string inputPath, Preset? preset = null)
    {
        var info = new FileInfo(inputPath);
        var steps = StepIds(preset);
        return new SongCheckpoint
        {
            InputPath = info.FullName,
            FileSize = info.Length,
            LastWriteUtcTicks = info.LastWriteTimeUtc.Ticks,
            PresetSignature = (preset ?? Preset.Default).Signature,
            Stages = steps.Select(id => new StageCheckpoint { Id = id }).ToList(),
        };
    }

    public static List<string> StepIds(Preset? preset)
    {
        preset ??= Preset.Default;
        if (preset.Graph != null)
            return preset.Graph.Nodes.Where(n => n.Type != GraphNodeType.Input).Select(n => n.Id).ToList();
        if (preset.MvsepPresetId.HasValue) return ["mvsep-preset"];
        if (IsStandardChain(preset)) return Chain.Steps.Select(s => s.Id).ToList();
        return Enumerable.Range(0, preset.Steps.Count).Select(i => $"step{i}").ToList();
    }

    public static bool IsStandardChain(Preset preset) =>
        preset.Id == "standard" && preset.Steps.Count == Chain.Steps.Count &&
        preset.Steps.Select((s, i) => s.ModelId == Chain.Steps[i].SepType).All(x => x);

    public StageCheckpoint StepAt(int index)
    {
        while (Stages.Count <= index) Stages.Add(new StageCheckpoint { Id = $"step{Stages.Count}" });
        return Stages[index];
    }

    public StageCheckpoint Stage(string id) => Stages.First(s => s.Id == id);

    /// <summary>Kimliğe göre aşama kaydını bulur; yoksa ekler (graf düğümleri).</summary>
    public StageCheckpoint StageFor(string id)
    {
        var stage = Stages.FirstOrDefault(s => s.Id == id);
        if (stage != null) return stage;
        stage = new StageCheckpoint { Id = id };
        Stages.Add(stage);
        return stage;
    }

    public bool MatchesSource(FileInfo info) =>
        string.Equals(InputPath, info.FullName, StringComparison.OrdinalIgnoreCase) &&
        FileSize == info.Length &&
        LastWriteUtcTicks == info.LastWriteTimeUtc.Ticks;

    public bool MatchesPreset(Preset preset) =>
        string.Equals(PresetSignature, preset.Signature, StringComparison.Ordinal);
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

public sealed record SeparationRequest(string InputPath, ChainStep Step, int? PresetId = null);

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
    string? ErrorMessage,
    string? SongFolder = null)
{
    public static PipelineResult Completed(string vocalPath, string? instrumentalPath, string? songFolder = null) =>
        new(true, vocalPath, instrumentalPath, null, null, songFolder);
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
