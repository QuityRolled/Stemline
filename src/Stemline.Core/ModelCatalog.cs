using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Stemline.Core;

/// <summary>Bir modelin add_opt alanı ve seçenekleri.</summary>
public sealed record AlgorithmField(
    string Name,
    string Text,
    IReadOnlyDictionary<string, string> Options,
    string DefaultKey,
    string ServerKey = "")
{
    public bool HasOptions => Options.Count > 0;

    /// <summary>MVSep web formundaki alan adı (ör. model_type); boşsa add_optN kullanılır.</summary>
    public string ServerKeyOrName => string.IsNullOrWhiteSpace(ServerKey) ? Name : ServerKey;
}

/// <summary>MVSep /api/app/algorithms çıktısındaki tek model.</summary>
public sealed record AlgorithmModel(
    int RenderId,
    string Name,
    int GroupId,
    string GroupName,
    string CategoryKey,
    IReadOnlyList<AlgorithmField> Fields,
    bool IsActive = true,
    IReadOnlyDictionary<string, string>? Outputs = null)
{
    /// <summary>MVSep grafik çıkış portları: port adı → sunucudaki dosya türü (ör. vocals → Vocals).</summary>
    public IReadOnlyDictionary<string, string> OutputPorts => Outputs ?? EmptyOutputs;
    private static readonly IReadOnlyDictionary<string, string> EmptyOutputs = new Dictionary<string, string>();

    public string Category => L.T("ModelGroup." + CategoryKey);
    public string DisplayName => Name;

    public string ParametersText
    {
        get
        {
            var parts = new List<string> { $"sep_type={RenderId}" };
            parts.AddRange(Fields.Select(f => $"{f.Name}={f.DefaultKey}"));
            return string.Join(", ", parts);
        }
    }
}

public enum CatalogSource
{
    Live,
    Cache,
    BuiltIn,
}

public sealed record CatalogResult(
    IReadOnlyList<AlgorithmModel> Models,
    CatalogSource Source,
    string Message)
{
    public static CatalogResult BuiltIn(string message) =>
        new(ModelCatalog.BuiltInModels, CatalogSource.BuiltIn, message);
}

/// <summary>
/// MVSep'in canlı model kataloğu. Token istemeyen /api/app/algorithms uç noktasından okur,
/// başarısız olursa diske önbelleğe, o da yoksa dahili kısa listeye düşer.
/// </summary>
public static class ModelCatalog
{
    public const string Endpoint =
        "https://mvsep.com/api/app/algorithms?scopes=single_upload,no_upload,matchering_upload";

    public static string DefaultCachePath => Path.Combine(AppPaths.LocalDataDir, "models-cache.json");

    public static readonly IReadOnlyList<AlgorithmModel> BuiltInModels =
    [
        new(20, "Demucs4 HT", 21, "Vocals / Instrumental", "vocal",
            [new("add_opt1", "Model type", new Dictionary<string, string>
            {
                ["0"] = "htdemucs_ft (High Quality, Slow)",
                ["1"] = "htdemucs (Good Quality, Fast)",
                ["2"] = "htdemucs_6s (6 stems, additional piano and guitar)",
            }, "0", "model_type")], true,
            new Dictionary<string, string> { ["vocals"] = "Vocals", ["drums"] = "Drums", ["bass"] = "Bass", ["other"] = "Other", ["instrumental"] = "Instrumental" }),
        new(138, "DeEffect vocals by gilliaan", 21, "Vocals / Instrumental", "vocal", [], true,
            new Dictionary<string, string> { ["vocals"] = "Dry vocals", ["other"] = "Other" }),
        new(47, "DeNoise by aufr33 and gabox", 21, "Vocals / Instrumental", "vocal",
            [new("add_opt1", "Model type", new Dictionary<string, string>
            {
                ["0"] = "aufr33 (Standard)",
                ["1"] = "aufr33 (Aggressive)",
                ["2"] = "gabox",
            }, "0", "model_type")], true,
            new Dictionary<string, string> { ["vocals"] = "Clean (dry)", ["other"] = "Noise" }),
        new(26, "Ensemble (vocals, instrum)", 23, "Ensembles", "ensemble", [], true,
            new Dictionary<string, string> { ["vocals"] = "Vocals", ["instrum"] = "Instrumental", ["other"] = "Other" }),
        new(49, "MVSep Karaoke (lead/back vocals)", 21, "Vocals / Instrumental", "vocal", [], true,
            new Dictionary<string, string> { ["vocals"] = "Vocals", ["instrum"] = "Instrumental", ["other"] = "Other" }),
    ];

    public static string CategoryFor(string? groupName)
    {
        var g = (groupName ?? "").Trim().ToLowerInvariant();
        return g switch
        {
            "vocals / instrumental" => "vocal",
            "multistem" => "multistem",
            "ensembles" => "ensemble",
            "drums, bass and synth" => "drumsbass",
            "midi" => "midi",
            "upscale and restoration" => "restoration",
            "effects" => "cleanup",
            "experimental and misc" => "experimental",
            "old models" => "old",
            "asr and tts" => "speech",
            _ => "other",
        };
    }

    public static IReadOnlyList<string> CategoryOrder { get; } =
        ["vocal", "multistem", "ensemble", "cleanup", "drumsbass", "midi", "restoration", "experimental", "speech", "old", "other"];

    public static IReadOnlyList<AlgorithmModel> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new JsonException("algorithms response is not an array");

        var models = new List<AlgorithmModel>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var renderId = GetInt(item, "render_id") ?? GetInt(item, "id");
            var name = GetString(item, "name") ?? "";
            if (renderId == null || name.Length == 0) continue;

            var groupId = GetInt(item, "algorithm_group_id") ?? 0;
            var outputs = ParseOutputs(item);
            var groupName = "";
            if (item.TryGetProperty("algorithm_group", out var group))
            {
                if (group.ValueKind == JsonValueKind.Object) groupName = GetString(group, "name") ?? "";
                else if (group.ValueKind == JsonValueKind.String) groupName = group.GetString() ?? "";
            }

            var fields = ParseFields(item);
            var active = true;
            if (item.TryGetProperty("is_active", out var activeEl))
            {
                active = activeEl.ValueKind switch
                {
                    JsonValueKind.False => false,
                    JsonValueKind.Number => activeEl.TryGetInt32(out var flag) && flag != 0,
                    JsonValueKind.String => activeEl.GetString() is not ("0" or "false" or "False"),
                    _ => true,
                };
            }
            models.Add(new AlgorithmModel(renderId.Value, name, groupId, groupName, CategoryFor(groupName), fields, active, outputs));
        }

        return models.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<AlgorithmField> ParseFields(JsonElement item)
    {
        var fields = new List<AlgorithmField>();
        if (!item.TryGetProperty("algorithm_fields", out var fieldsEl) || fieldsEl.ValueKind != JsonValueKind.Array)
            return fields;

        foreach (var f in fieldsEl.EnumerateArray())
        {
            if (f.ValueKind != JsonValueKind.Object) continue;
            var fieldName = GetString(f, "name") ?? "";
            if (!fieldName.StartsWith("add_opt", StringComparison.Ordinal)) continue;

            var options = new Dictionary<string, string>();
            var optionsRaw = f.TryGetProperty("options", out var optEl)
                ? optEl.ValueKind == JsonValueKind.String ? optEl.GetString() : optEl.GetRawText()
                : null;
            if (!string.IsNullOrWhiteSpace(optionsRaw))
            {
                try
                {
                    using var optDoc = JsonDocument.Parse(optionsRaw!);
                    if (optDoc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var p in optDoc.RootElement.EnumerateObject())
                            options[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText();
                    }
                }
                catch (JsonException)
                {
                    // Seçenekler okunamazsa alan boş seçenekli kalır; kullanıcı serbest metin girebilir.
                }
            }

            var defaultKey = GetString(f, "default_key") ?? "";
            if (defaultKey.Length == 0 && options.Count > 0) defaultKey = options.Keys.First();
            var serverKey = GetString(f, "server_key") ?? "";
            fields.Add(new AlgorithmField(fieldName, GetString(f, "text") ?? fieldName, options, defaultKey, serverKey));
        }

        return fields.OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
    }

    private static Dictionary<string, string>? ParseOutputs(JsonElement item)
    {
        if (!item.TryGetProperty("outputs", out var el)) return null;
        var raw = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ValueKind == JsonValueKind.Object ? el.GetRawText() : null;
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw!);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) map[p.Name] = p.Value.GetString() ?? "";
            return map.Count > 0 ? map : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Diskteki model önbelleğini okur; yoksa dahili listeyi döndürür.</summary>
    public static IReadOnlyList<AlgorithmModel> CachedOrBuiltIn()
    {
        try
        {
            var cached = TryReadCache(DefaultCachePath);
            if (cached != null) return cached;
        }
        catch
        {
            // önbellek okunamazsa dahili liste kullanılır
        }
        return BuiltInModels;
    }

    public static AlgorithmModel? FindModel(int renderId, IReadOnlyList<AlgorithmModel>? models = null) =>
        (models ?? CachedOrBuiltIn()).FirstOrDefault(m => m.RenderId == renderId);

    private static string NormalizeKey(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    /// <summary>Graf seçeneği anahtarını API'nin beklediği add_optN anahtarına çevirir.</summary>
    public static string ApiOptionKey(int renderId, string key, IReadOnlyList<AlgorithmModel>? models = null)
    {
        if (System.Text.RegularExpressions.Regex.IsMatch(key, "^add_opt\\d+$")) return key;
        var model = FindModel(renderId, models);
        if (model != null)
        {
            var normalized = NormalizeKey(key);
            foreach (var field in model.Fields)
            {
                if (string.Equals(field.Name, key, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(field.ServerKeyOrName, key, StringComparison.OrdinalIgnoreCase) ||
                    NormalizeKey(field.Text) == normalized)
                    return field.Name;
            }
        }
        return key;
    }

    /// <summary>add_optN anahtarını MVSep grafiğindeki sunucu anahtarına (ör. model_type) çevirir.</summary>
    public static string ServerOptionKey(int renderId, string key, IReadOnlyList<AlgorithmModel>? models = null)
    {
        var model = FindModel(renderId, models);
        if (model != null)
        {
            foreach (var field in model.Fields)
            {
                if (string.Equals(field.Name, key, StringComparison.OrdinalIgnoreCase))
                    return field.ServerKeyOrName;
            }
        }
        return key;
    }

    public static async Task<CatalogResult> LoadAsync(
        HttpClient? http,
        string? cachePath = null,
        CancellationToken ct = default)
    {
        cachePath ??= DefaultCachePath;
        var client = http ?? SharedHttp;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
            request.Headers.UserAgent.ParseAdd("Stemline/1.3 (Windows desktop)");
            using var response = await client.SendAsync(request, cts.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var models = Parse(json);
            if (models.Count == 0) throw new JsonException("no models in response");
            TryWriteCache(cachePath, json);
            return new CatalogResult(models, CatalogSource.Live, L.F("CatalogLive", models.Count));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var cached = TryReadCache(cachePath);
            if (cached != null)
                return new CatalogResult(cached, CatalogSource.Cache, L.F("CatalogCache", cached.Count, ex.Message));
            return CatalogResult.BuiltIn(L.F("CatalogBuiltIn", BuiltInModels.Count, ex.Message));
        }
    }

    private static readonly HttpClient SharedHttp = new(new SocketsHttpHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.All,
        ConnectTimeout = TimeSpan.FromSeconds(10),
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static IReadOnlyList<AlgorithmModel>? TryReadCache(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var models = Parse(File.ReadAllText(path, Encoding.UTF8));
            return models.Count > 0 ? models : null;
        }
        catch
        {
            return null;
        }
    }

    private static void TryWriteCache(string path, string json)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            // Önbellek yazılamazsa canlı liste yine kullanılır.
        }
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
}
