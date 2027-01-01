using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stemline.Core;

/// <summary>Preset adımı: model + add_opt seçenekleri + çıktı biçimi (1 WAV 16-bit, 2 FLAC 16-bit).</summary>
public sealed class PresetStep
{
    public int ModelId { get; set; }
    public string ModelName { get; set; } = "";
    public Dictionary<string, string> Options { get; set; } = [];
    public int OutputFormat { get; set; } = Chain.OutputFormatWav16;

    public string Extension => OutputFormat == 2 ? ".flac" : ".wav";

    public PresetStep Clone() => new()
    {
        ModelId = ModelId,
        ModelName = ModelName,
        Options = new Dictionary<string, string>(Options),
        OutputFormat = NormalizeFormat(OutputFormat),
    };

    public static int NormalizeFormat(int format) => format == 2 ? 2 : Chain.OutputFormatWav16;

    public ChainStep ToChainStep(string id, string stageFile) =>
        new(id, string.IsNullOrWhiteSpace(ModelName) ? $"Model {ModelId}" : ModelName, ModelId,
            new Dictionary<string, string>(Options), ModelName, stageFile, NormalizeFormat(OutputFormat));
}

public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public List<PresetStep> Steps { get; set; } = [];

    /// <summary>MVSep hesabına kayıtlı bir presetin kimliği. Doluysa adımlar yerine MVSep'teki preset çalıştırılır.</summary>
    public int? MvsepPresetId { get; set; }

    /// <summary>MVSep web preset grafiği (paralel dallar ve ensemble düğümleri). Doluysa adımlar yerine grafik çalışır.</summary>
    public PresetGraph? Graph { get; set; }

    [JsonIgnore]
    public bool IsMvsepPreset => MvsepPresetId.HasValue && Graph == null;

    [JsonIgnore]
    public bool IsGraphPreset => Graph != null;

    [JsonIgnore]
    public string Signature
    {
        get
        {
            if (MvsepPresetId.HasValue && Graph == null) return "mvsep:" + MvsepPresetId.Value.ToString(CultureInfo.InvariantCulture);
            if (Graph != null) return "graph:" + GraphSignature(Graph);
            var sb = new StringBuilder();
            foreach (var step in Steps)
            {
                sb.Append(step.ModelId).Append('|').Append(PresetStep.NormalizeFormat(step.OutputFormat)).Append('|');
                foreach (var kv in step.Options.OrderBy(k => k.Key, StringComparer.Ordinal))
                    sb.Append(kv.Key).Append('=').Append(kv.Value).Append(';');
                sb.Append('\n');
            }
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant()[..16];
        }
    }

    private static string GraphSignature(PresetGraph graph)
    {
        var sb = new StringBuilder();
        foreach (var node in graph.Nodes)
        {
            sb.Append(node.Id).Append(':').Append(node.Type).Append(':');
            switch (node.Type)
            {
                case GraphNodeType.Algorithm:
                    sb.Append(node.RenderId).Append('|').Append(PresetStep.NormalizeFormat(node.OutputFormat)).Append('|');
                    foreach (var kv in node.Options.OrderBy(k => k.Key, StringComparer.Ordinal))
                        sb.Append(kv.Key).Append('=').Append(kv.Value).Append(';');
                    break;
                case GraphNodeType.Ensemble:
                    sb.Append(node.Inputs).Append('|').Append(node.Weights).Append('|').Append(node.Mode);
                    break;
                case GraphNodeType.Output:
                    sb.Append(node.Label);
                    break;
            }
            sb.Append('\n');
        }
        foreach (var edge in graph.Edges)
            sb.Append(edge.FromNode).Append('.').Append(edge.FromPort).Append("->").Append(edge.ToNode).Append('.').Append(edge.ToPort).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant()[..16];
    }

    public Preset Clone() => new()
    {
        Id = Id,
        Name = Name,
        Steps = Steps.Select(s => s.Clone()).ToList(),
        MvsepPresetId = MvsepPresetId,
        Graph = Graph?.Clone(),
    };

    public static Preset FromChain() => new()
    {
        Id = "standard",
        Name = L.T("PresetStandardName"),
        Steps = Chain.Steps.Select(s => new PresetStep
        {
            ModelId = s.SepType,
            ModelName = s.Title,
            Options = new Dictionary<string, string>(s.AddOptions),
            OutputFormat = Chain.OutputFormatWav16,
        }).ToList(),
    };

    public static Preset Default => FromChain();
}

public sealed class PresetLibrary
{
    public List<Preset> Presets { get; set; } = [];
    public List<string?> Slots { get; set; } = new List<string?>(Enumerable.Repeat<string?>(null, PresetStore.SlotCount));
}

public sealed class PresetFormatException : Exception
{
    public PresetFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Preset'lerin ve 9 hızlı slotun kalıcı deposu (%APPDATA%\Stemline\presets.json).</summary>
public sealed class PresetStore
{
    public const int SlotCount = 9;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _filePath;
    public string FilePath => _filePath;

    public PresetStore(string? directory = null, string? fileName = "presets.json")
    {
        _filePath = Path.Combine(directory ?? AppPaths.AppDataDir, fileName ?? "presets.json");
    }

    public PresetLibrary Load(Action<string>? log = null)
    {
        try
        {
            if (!File.Exists(_filePath))
                return CreateDefault();
            var lib = JsonSerializer.Deserialize<PresetLibrary>(File.ReadAllText(_filePath, Encoding.UTF8), JsonOptions);
            if (lib == null || lib.Presets == null) return CreateDefault();
            NormalizeLibrary(lib);
            return lib;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            log?.Invoke(L.F("PresetLoadFailed", ex.Message));
            return CreateDefault();
        }
    }

    public void Save(PresetLibrary library)
    {
        NormalizeLibrary(library);
        var dir = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(library, JsonOptions), new UTF8Encoding(false));
        File.Move(tmp, _filePath, overwrite: true);
    }

    private static void NormalizeLibrary(PresetLibrary lib)
    {
        lib.Presets ??= [];
        foreach (var p in lib.Presets)
        {
            p.Steps ??= [];
            if (string.IsNullOrWhiteSpace(p.Id)) p.Id = Guid.NewGuid().ToString("N");
            foreach (var s in p.Steps) s.OutputFormat = PresetStep.NormalizeFormat(s.OutputFormat);
            if (p.Graph != null)
            {
                p.Graph.Nodes ??= [];
                p.Graph.Edges ??= [];
                foreach (var n in p.Graph.Nodes) n.OutputFormat = PresetStep.NormalizeFormat(n.OutputFormat);
            }
        }
        var slots = new List<string?>();
        for (var i = 0; i < SlotCount; i++)
            slots.Add(lib.Slots != null && i < lib.Slots.Count ? lib.Slots[i] : null);
        // Silinmiş preset'e işaret eden slotları temizle.
        for (var i = 0; i < slots.Count; i++)
            if (slots[i] != null && lib.Presets.All(p => p.Id != slots[i])) slots[i] = null;
        lib.Slots = slots;
    }

    private static PresetLibrary CreateDefault()
    {
        var preset = Preset.FromChain();
        var lib = new PresetLibrary { Presets = [preset], Slots = Enumerable.Repeat<string?>(null, SlotCount).ToList() };
        lib.Slots[0] = preset.Id;
        return lib;
    }

    // ------------------------------------------------------------------
    // Preset işlemleri
    // ------------------------------------------------------------------

    public static Preset Add(PresetLibrary lib, string name, IEnumerable<PresetStep> steps, string? id = null)
    {
        var preset = new Preset
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id!,
            Name = ValidName(name),
            Steps = steps.Select(s => s.Clone()).ToList(),
        };
        lib.Presets.Add(preset);
        return preset;
    }

    public static Preset AddGraph(PresetLibrary lib, string name, PresetGraph graph, string? id = null)
    {
        graph.Validate();
        var preset = new Preset
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id!,
            Name = ValidName(name),
            Graph = graph.Clone(),
        };
        lib.Presets.Add(preset);
        return preset;
    }

    public static void Update(PresetLibrary lib, string id, string name, IEnumerable<PresetStep> steps)
    {
        var preset = Find(lib, id);
        preset.Name = ValidName(name);
        if (preset.Graph != null) return; // Grafik presetler düzenleyicide yalnızca yeniden adlandırılır.
        preset.Steps = steps.Select(s => s.Clone()).ToList();
    }

    /// <summary>Grafik presetini (veya lineer presetini grafik presetine dönüştürüp) adıyla birlikte günceller.</summary>
    public static void UpdateGraph(PresetLibrary lib, string id, string name, PresetGraph graph)
    {
        graph.Validate();
        var preset = Find(lib, id);
        preset.Name = ValidName(name);
        preset.Graph = graph.Clone();
        preset.Steps = [];
        preset.MvsepPresetId = null;
    }

    public static bool Rename(PresetLibrary lib, string id, string newName)
    {
        var preset = lib.Presets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return false;
        var name = ValidName(newName);
        if (preset.Name == name) return false;
        preset.Name = name;
        return true;
    }

    public static Preset Duplicate(PresetLibrary lib, string id)
    {
        var source = Find(lib, id);
        var copy = source.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = UniqueName(lib, source.Name + " " + L.T("PresetCopySuffix"));
        lib.Presets.Insert(lib.Presets.IndexOf(source) + 1, copy);
        return copy;
    }

    public static bool Delete(PresetLibrary lib, string id)
    {
        if (lib.Presets.Count <= 1) return false;
        var preset = lib.Presets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return false;
        lib.Presets.Remove(preset);
        for (var i = 0; i < lib.Slots.Count; i++)
            if (lib.Slots[i] == id) lib.Slots[i] = null;
        return true;
    }

    public static bool Move(PresetLibrary lib, string id, int delta)
    {
        var index = lib.Presets.FindIndex(p => p.Id == id);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= lib.Presets.Count) return false;
        (lib.Presets[index], lib.Presets[target]) = (lib.Presets[target], lib.Presets[index]);
        return true;
    }

    public static void AssignSlot(PresetLibrary lib, int slotIndex, string? presetId)
    {
        if (slotIndex < 0 || slotIndex >= SlotCount) return;
        NormalizeLibrary(lib);
        if (presetId != null && lib.Presets.All(p => p.Id != presetId)) return;
        lib.Slots[slotIndex] = presetId;
    }

    public static Preset? SlotPreset(PresetLibrary lib, int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= SlotCount || lib.Slots == null) return null;
        var id = slotIndex < lib.Slots.Count ? lib.Slots[slotIndex] : null;
        return id == null ? null : lib.Presets.FirstOrDefault(p => p.Id == id);
    }

    public static int SlotOf(PresetLibrary lib, string presetId)
    {
        NormalizeLibrary(lib);
        return lib.Slots.FindIndex(s => s == presetId);
    }

    public static int PresetIndex(PresetLibrary lib, string id) => lib.Presets.FindIndex(p => p.Id == id);

    private static Preset Find(PresetLibrary lib, string id) =>
        lib.Presets.FirstOrDefault(p => p.Id == id) ?? throw new PresetFormatException(L.T("PresetNotFound"));

    private static string ValidName(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) throw new PresetFormatException(L.T("PresetErrNameEmpty"));
        return trimmed.Length > 80 ? trimmed[..80] : trimmed;
    }

    private static string UniqueName(PresetLibrary lib, string baseName)
    {
        if (lib.Presets.All(p => !string.Equals(p.Name, baseName, StringComparison.OrdinalIgnoreCase)))
            return baseName;
        for (var i = 2; i < 1000; i++)
        {
            var candidate = $"{baseName} ({i})";
            if (lib.Presets.All(p => !string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
        return baseName;
    }

    // ------------------------------------------------------------------
    // Dışa / içe aktarma
    // ------------------------------------------------------------------

    /// <summary>
    /// Preseti MVSep web preset grafiği biçiminde dışa aktarır. Kayıtlı MVSep preseti (preset_id) ise
    /// kimliğini koruyan Stemline JSON'u yazılır. Lineer Stemline adımları eşdeğer grafiğe çevrilir.
    /// </summary>
    public static string ExportJson(Preset preset, IReadOnlyList<AlgorithmModel>? models = null)
    {
        if (preset.Graph != null)
            return PresetGraphIO.Write(preset.Name, preset.Graph);

        if (preset.MvsepPresetId.HasValue)
        {
            var dto = new PresetFileDto
            {
                Format = PresetFileDto.StemlineFormat,
                FormatVersion = 1,
                Name = preset.Name,
                MvsepPresetId = preset.MvsepPresetId,
                Steps = [],
            };
            return JsonSerializer.Serialize(dto, JsonOptions);
        }

        var graph = PresetGraph.FromSteps(preset.Steps, models);
        return PresetGraphIO.Write(preset.Name, graph);
    }

    /// <summary>
    /// MVSep preset grafiği JSON'unu, eski Stemline preset JSON'unu, MVSep preset bağlantısını
    /// (https://mvsep.com/presets?load=ID) veya {"preset_id": ID} içeriğini okur.
    /// </summary>
    public static Preset ImportJson(string content, IReadOnlyList<AlgorithmModel>? models = null)
    {
        var text = (content ?? "").Trim();
        if (text.Length == 0) throw new PresetFormatException(L.T("PresetErrEmpty"));

        // MVSep preset bağlantısı: https://mvsep.com/presets?load=1628
        var linkMatch = System.Text.RegularExpressions.Regex.Match(
            text, @"mvsep\.(?:com|ru)/(?:[a-z]{2}/)?presets\?load=(\d+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (linkMatch.Success)
            return MvsepPreset(int.Parse(linkMatch.Groups[1].Value, CultureInfo.InvariantCulture));

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text);
        }
        catch (JsonException ex)
        {
            throw new PresetFormatException(L.T("PresetErrJson"), ex);
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new PresetFormatException(L.T("PresetErrInvalid"));

            // MVSep web preset grafiği: {"name": "...", "graph": {"version": 1, "nodes": {...}, "edges": [...]}}
            if (root.TryGetProperty("graph", out _))
                return PresetGraphIO.Parse(root, models);

            // MVSep preset referansı: {"preset_id": 1628} veya {"mvsep_preset_id": 1628}
            var mvsepId = GetInt(root, "preset_id") ?? GetInt(root, "mvsep_preset_id") ?? GetInt(root, "mvsepPresetId");
            if (mvsepId.HasValue && !root.TryGetProperty("steps", out _))
                return MvsepPreset(mvsepId.Value, GetString(root, "name"));

            if (!root.TryGetProperty("steps", out var stepsEl) || stepsEl.ValueKind != JsonValueKind.Array)
                throw new PresetFormatException(L.T("PresetErrNoSteps"));

            var format = GetString(root, "format");
            if (!string.IsNullOrEmpty(format) && !string.Equals(format, PresetFileDto.StemlineFormat, StringComparison.OrdinalIgnoreCase))
                throw new PresetFormatException(L.F("PresetErrUnsupportedFormat", format));

            var name = (GetString(root, "name") ?? "").Trim();
            if (name.Length == 0) name = L.T("PresetImportedName");

            var steps = new List<PresetStep>();
            var index = 0;
            foreach (var stepEl in stepsEl.EnumerateArray())
            {
                index++;
                if (stepEl.ValueKind != JsonValueKind.Object)
                    throw new PresetFormatException(L.F("PresetErrStepInvalid", index));
                var modelId = GetInt(stepEl, "modelId") ?? GetInt(stepEl, "model_id") ?? GetInt(stepEl, "sep_type") ?? GetInt(stepEl, "sepType");
                if (modelId == null || modelId <= 0)
                    throw new PresetFormatException(L.F("PresetErrStepModel", index));
                var modelName = GetString(stepEl, "modelName") ?? GetString(stepEl, "model_name") ?? GetString(stepEl, "name")
                    ?? models?.FirstOrDefault(m => m.RenderId == modelId.Value)?.Name ?? $"Model {modelId}";
                var formatValue = GetInt(stepEl, "outputFormat") ?? GetInt(stepEl, "output_format") ?? Chain.OutputFormatWav16;

                var options = new Dictionary<string, string>();
                if (stepEl.TryGetProperty("options", out var optionsEl) && optionsEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var p in optionsEl.EnumerateObject())
                        options[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText();
                }
                foreach (var p in stepEl.EnumerateObject())
                {
                    if (System.Text.RegularExpressions.Regex.IsMatch(p.Name, "^add_opt\\d+$"))
                        options[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText();
                }
                foreach (var key in options.Keys.ToList())
                {
                    if (!System.Text.RegularExpressions.Regex.IsMatch(key, "^add_opt\\d+$"))
                        options.Remove(key);
                }

                steps.Add(new PresetStep
                {
                    ModelId = modelId.Value,
                    ModelName = modelName,
                    Options = options,
                    OutputFormat = PresetStep.NormalizeFormat(formatValue),
                });
            }

            if (steps.Count == 0)
                throw new PresetFormatException(L.T("PresetErrNoSteps"));

            var imported = new Preset
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Steps = steps,
                MvsepPresetId = mvsepId,
            };
            return imported;
        }
    }

    private static Preset MvsepPreset(int presetId, string? name = null)
    {
        if (presetId <= 0) throw new PresetFormatException(L.T("PresetErrInvalid"));
        var display = string.IsNullOrWhiteSpace(name) ? $"MVSep preset {presetId}" : name!.Trim();
        return new Preset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = display,
            MvsepPresetId = presetId,
        };
    }

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s)) return s;
        return null;
    }

    private sealed class PresetFileDto
    {
        public const string StemlineFormat = "stemline-preset";
        public string Format { get; set; } = StemlineFormat;
        public int FormatVersion { get; set; } = 1;
        public string Name { get; set; } = "";
        public int? MvsepPresetId { get; set; }
        public List<PresetStepDto> Steps { get; set; } = [];
    }

    private sealed class PresetStepDto
    {
        public int ModelId { get; set; }
        public string ModelName { get; set; } = "";
        public Dictionary<string, string> Options { get; set; } = [];
        public int OutputFormat { get; set; } = Chain.OutputFormatWav16;
    }
}
