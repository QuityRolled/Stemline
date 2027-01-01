using System.Net;
using System.Text;
using System.Text.Json;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

public sealed class PresetStoreTests
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "stemline-preset-" + Guid.NewGuid().ToString("N"));

    public PresetStoreTests() => L.Language = AppLanguage.English;

    private static PresetStep Step(int modelId, string name, string opt = "", int format = 1) => new()
    {
        ModelId = modelId,
        ModelName = name,
        Options = opt.Length == 0 ? [] : new Dictionary<string, string> { ["add_opt1"] = opt },
        OutputFormat = format,
    };

    [Fact]
    public void Store_DefaultLibrary_HasStandardPresetInSlotOne_AndPersistsChanges()
    {
        try
        {
            var store = new PresetStore(_dir);
            var lib = store.Load();
            Assert.Single(lib.Presets);
            Assert.Equal(PresetStore.SlotCount, lib.Slots.Count);
            Assert.Equal(lib.Presets[0].Id, lib.Slots[0]);
            Assert.Equal([20, 138, 47], lib.Presets[0].Steps.Select(s => s.ModelId));

            var custom = PresetStore.Add(lib, "My chain", [Step(20, "Demucs4 HT", "1", 2), Step(138, "DeEffect")]);
            PresetStore.AssignSlot(lib, 4, custom.Id);
            store.Save(lib);

            var reloaded = store.Load();
            Assert.Equal(2, reloaded.Presets.Count);
            Assert.Equal("My chain", reloaded.Presets[1].Name);
            Assert.Equal(2, reloaded.Presets[1].Steps[0].OutputFormat);
            Assert.Equal(custom.Id, PresetStore.SlotPreset(reloaded, 4)?.Id);
        }
        finally
        {
            try { Directory.Delete(_dir, true); } catch { }
        }
    }

    [Fact]
    public void Library_RenameCopyDeleteMove_WorksAndKeepsSlotsConsistent()
    {
        var lib = new PresetLibrary { Presets = [Preset.FromChain()], Slots = new List<string?>(Enumerable.Repeat<string?>(null, PresetStore.SlotCount)) };
        var a = lib.Presets[0];
        var b = PresetStore.Add(lib, "B", [Step(26, "Ensemble")]);
        var c = PresetStore.Add(lib, "C", [Step(49, "Karaoke")]);
        PresetStore.AssignSlot(lib, 0, a.Id);
        PresetStore.AssignSlot(lib, 1, b.Id);

        Assert.True(PresetStore.Rename(lib, b.Id, "B renamed"));
        Assert.Equal("B renamed", lib.Presets[1].Name);
        Assert.Throws<PresetFormatException>(() => PresetStore.Rename(lib, b.Id, "   "));

        var copy = PresetStore.Duplicate(lib, b.Id);
        Assert.NotEqual(b.Id, copy.Id);
        Assert.StartsWith("B renamed", copy.Name);
        Assert.NotEqual("B renamed", copy.Name);
        Assert.Equal(4, lib.Presets.Count);
        Assert.Same(copy, lib.Presets[2]);

        Assert.Equal(3, lib.Presets.IndexOf(c));
        Assert.True(PresetStore.Move(lib, c.Id, -1));
        Assert.Equal(2, lib.Presets.IndexOf(c));
        Assert.False(PresetStore.Move(lib, c.Id, 99));

        Assert.True(PresetStore.Delete(lib, b.Id));
        Assert.Null(lib.Slots[1]);
        while (lib.Presets.Count > 1) Assert.True(PresetStore.Delete(lib, lib.Presets[0].Id));
        Assert.False(PresetStore.Delete(lib, lib.Presets[0].Id));
    }

    [Fact]
    public void ExportImport_RoundTripsLinearPresetAsMvsepGraph()
    {
        var preset = new Preset
        {
            Name = "Vocal + FLAC",
            Steps =
            {
                Step(20, "Demucs4 HT", "0", 2),
                new PresetStep { ModelId = 138, ModelName = "DeEffect", OutputFormat = 1 },
            },
        };

        var json = PresetStore.ExportJson(preset);
        using (var doc = JsonDocument.Parse(json))
        {
            var root = doc.RootElement;
            Assert.Equal("Vocal + FLAC", root.GetProperty("name").GetString());
            Assert.False(root.TryGetProperty("format", out _));
            var graph = root.GetProperty("graph");
            Assert.Equal(1, graph.GetProperty("version").GetInt32());
            var n1 = graph.GetProperty("nodes").GetProperty("n1");
            Assert.Equal("algorithm", n1.GetProperty("type").GetString());
            Assert.Equal(20, n1.GetProperty("params").GetProperty("render_id").GetInt32());
            Assert.Equal("0", n1.GetProperty("params").GetProperty("options").GetProperty("model_type").GetString());
            Assert.Equal(2, n1.GetProperty("params").GetProperty("output_format").GetInt32());
            var n2 = graph.GetProperty("nodes").GetProperty("n2");
            Assert.Equal("algorithm", n2.GetProperty("type").GetString());
            Assert.Equal(138, n2.GetProperty("params").GetProperty("render_id").GetInt32());
            Assert.Equal(5, graph.GetProperty("nodes").EnumerateObject().Count()); // input + 2 algorithm + 2 output
            Assert.Equal(4, graph.GetProperty("edges").GetArrayLength());
        }

        var imported = PresetStore.ImportJson(json);
        Assert.Equal("Vocal + FLAC", imported.Name);
        Assert.False(imported.IsMvsepPreset);
        Assert.True(imported.IsGraphPreset);
        Assert.Empty(imported.Steps);
        var importedGraph = imported.Graph!;
        Assert.Equal([20, 138], importedGraph.AlgorithmNodes.Select(n => n.RenderId));
        Assert.Equal(2, importedGraph.AlgorithmNodes.First().OutputFormat);
        Assert.Equal(1, importedGraph.AlgorithmNodes.Last().OutputFormat);
        Assert.Equal("0", importedGraph.AlgorithmNodes.First().Options["model_type"]);
        Assert.Equal(["Vocal", "Instrumental"], importedGraph.OutputNodes.Select(n => n.Label));
        Assert.NotEqual(preset.Id, imported.Id);
    }

    [Fact]
    public void Import_AcceptsMvsepFieldAliases()
    {
        const string json = """
        {
          "name": "Alias preset",
          "steps": [
            { "sep_type": 20, "model_name": "Demucs4 HT", "add_opt1": "1", "output_format": 2 }
          ]
        }
        """;
        var imported = PresetStore.ImportJson(json);
        Assert.Equal(20, imported.Steps[0].ModelId);
        Assert.Equal("Demucs4 HT", imported.Steps[0].ModelName);
        Assert.Equal("1", imported.Steps[0].Options["add_opt1"]);
        Assert.Equal(2, imported.Steps[0].OutputFormat);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{ \"name\": \"x\", \"steps\": [] }")]
    [InlineData("{ \"name\": \"x\", \"steps\": [ { \"modelName\": \"no id\" } ] }")]
    [InlineData("{ \"name\": \"x\", \"format\": \"something-else\", \"steps\": [ { \"modelId\": 20 } ] }")]
    public void Import_RejectsBrokenOrIncompleteFiles_WithClearMessage(string content)
    {
        var ex = Assert.Throws<PresetFormatException>(() => PresetStore.ImportJson(content));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        Assert.DoesNotContain("PresetErr", ex.Message);
    }

    [Fact]
    public void Import_MvsepLinkAndPresetId_AreVerifiedReferenceOnly()
    {
        var fromLink = PresetStore.ImportJson("https://mvsep.com/presets?load=1628");
        Assert.True(fromLink.IsMvsepPreset);
        Assert.Equal(1628, fromLink.MvsepPresetId);
        Assert.Empty(fromLink.Steps);
        Assert.Contains("1628", fromLink.Name);

        var fromJson = PresetStore.ImportJson("{ \"preset_id\": 2221, \"name\": \"Karaoke preset\" }");
        Assert.Equal(2221, fromJson.MvsepPresetId);
        Assert.Equal("Karaoke preset", fromJson.Name);

        var exported = PresetStore.ExportJson(fromJson);
        Assert.Contains("\"mvsepPresetId\": 2221", exported);
        Assert.Equal("mvsep:1628", fromLink.Signature);
    }
}

public sealed class ModelCatalogTests
{
    public ModelCatalogTests() => L.Language = AppLanguage.English;

    private const string SampleJson = """
    [
      {
        "id": 1, "render_id": 20, "name": "Demucs4 HT",
        "algorithm_group_id": 21, "algorithm_group": { "name": "Vocals / Instrumental" },
        "algorithm_fields": [
          { "name": "add_opt1", "text": "Model type", "options": "{\"0\":\"htdemucs_ft\",\"1\":\"htdemucs\"}", "default_key": "1" }
        ],
        "is_active": 1
      },
      {
        "id": 2, "render_id": 37, "name": "DrumSep",
        "algorithm_group_id": 20, "algorithm_group": { "name": "Drums, Bass and Synth" },
        "algorithm_fields": [
          { "name": "add_opt1", "text": "Model Type", "options": "{\"0\":\"HDemucs\"}", "default_key": "0" },
          { "name": "add_opt2", "text": "Prompt", "options": "", "default_key": "" }
        ],
        "is_active": 1
      },
      {
        "id": 3, "render_id": 151, "name": "Stable Audio 3",
        "algorithm_group_id": 10, "algorithm_group": { "name": "Experimental and Misc" },
        "algorithm_fields": [],
        "is_active": 0
      }
    ]
    """;

    [Fact]
    public void Parse_ReadsModelsGroupsFieldsAndOptions()
    {
        var models = ModelCatalog.Parse(SampleJson);
        Assert.Equal(3, models.Count);

        var demucs = models.Single(m => m.RenderId == 20);
        Assert.Equal("vocal", demucs.CategoryKey);
        var field = Assert.Single(demucs.Fields);
        Assert.Equal("add_opt1", field.Name);
        Assert.Equal("Model type", field.Text);
        Assert.Equal("1", field.DefaultKey);
        Assert.Equal("htdemucs_ft", field.Options["0"]);

        var drums = models.Single(m => m.RenderId == 37);
        Assert.Equal("drumsbass", drums.CategoryKey);
        Assert.Equal(2, drums.Fields.Count);
        Assert.False(drums.Fields[1].HasOptions);

        var experimental = models.Single(m => m.RenderId == 151);
        Assert.Equal("experimental", experimental.CategoryKey);
        Assert.False(experimental.IsActive);
    }

    [Theory]
    [InlineData("Vocals / Instrumental", "vocal")]
    [InlineData("Multistem", "multistem")]
    [InlineData("Ensembles", "ensemble")]
    [InlineData("Effects", "cleanup")]
    [InlineData("Drums, Bass and Synth", "drumsbass")]
    [InlineData("MIDI", "midi")]
    [InlineData("Upscale and Restoration", "restoration")]
    [InlineData("Experimental and Misc", "experimental")]
    [InlineData("ASR and TTS", "speech")]
    [InlineData("Old Models", "old")]
    [InlineData("Bilinmeyen", "other")]
    public void CategoryFor_MapsAllLiveGroups(string group, string expected) =>
        Assert.Equal(expected, ModelCatalog.CategoryFor(group));

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("offline");
    }

    private sealed class JsonHandler : HttpMessageHandler
    {
        private readonly string _json;
        public JsonHandler(string json) => _json = json;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_json, Encoding.UTF8, "application/json") });
    }

    [Fact]
    public async Task LoadAsync_FallsBackToCacheThenBuiltIn_AndShowsStatus()
    {
        var dir = Path.Combine(Path.GetTempPath(), "stemline-catalog-" + Guid.NewGuid().ToString("N"));
        var cache = Path.Combine(dir, "models-cache.json");
        try
        {
            using var failing = new HttpClient(new FailingHandler());
            var builtIn = await ModelCatalog.LoadAsync(failing, cache, CancellationToken.None);
            Assert.Equal(CatalogSource.BuiltIn, builtIn.Source);
            Assert.Equal(ModelCatalog.BuiltInModels.Count, builtIn.Models.Count);
            Assert.Contains("built-in", builtIn.Message, StringComparison.OrdinalIgnoreCase);

            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(cache, SampleJson);
            var fromCache = await ModelCatalog.LoadAsync(failing, cache, CancellationToken.None);
            Assert.Equal(CatalogSource.Cache, fromCache.Source);
            Assert.Equal(3, fromCache.Models.Count);
            Assert.Contains("cache", fromCache.Message, StringComparison.OrdinalIgnoreCase);

            using var live = new HttpClient(new JsonHandler(SampleJson));
            var fresh = await ModelCatalog.LoadAsync(live, cache, CancellationToken.None);
            Assert.Equal(CatalogSource.Live, fresh.Source);
            Assert.Contains("live", fresh.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}

public sealed class OutputLayoutTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stemline-layout-" + Guid.NewGuid().ToString("N"));
    private readonly string _work;
    private readonly string _out;

    public OutputLayoutTests()
    {
        L.Language = AppLanguage.English;
        _work = Path.Combine(_root, "work");
        _out = Path.Combine(_root, "out");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private string Input(string dir, string name = "Fist Bump.mp3")
    {
        var path = Path.Combine(_root, dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes("fake-mp3-input"));
        return path;
    }

    private AppSettings Settings(bool cleanTemps = false) => new()
    {
        ApiKey = "super-secret-token-123",
        ServerId = "global",
        TimeoutSeconds = 30,
        OutputFolder = _out,
        CleanTempsAfterRun = cleanTemps,
    };

    private static string Text(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var marker = Encoding.ASCII.GetBytes("DATA");
        var idx = bytes.AsSpan().IndexOf(marker);
        return Encoding.ASCII.GetString(idx >= 0 ? bytes[(idx + 4)..] : bytes[44..]);
    }

    private static Preset CustomPreset(bool flac = false)
    {
        var format = flac ? 2 : 1;
        return new Preset
        {
            Name = "Custom two-step",
            Steps =
            {
                new PresetStep { ModelId = 20, ModelName = "Demucs4 HT", Options = new Dictionary<string, string> { ["add_opt1"] = "2" }, OutputFormat = format },
                new PresetStep { ModelId = 138, ModelName = "DeEffect vocals by gilliaan", OutputFormat = format },
            },
        };
    }

    [Fact]
    public async Task NewJob_CreatesSongFolderWithTempsPerStep_AndFinalFilesAtRoot()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var input = Input("src");

        var result = await runner.RunAsync(input, Settings(), CustomPreset(), _ => { }, _ => { }, CancellationToken.None);

        var songDir = Path.Combine(_out, "Fist Bump");
        Assert.True(result.Success);
        Assert.Equal(songDir, result.SongFolder);
        Assert.Equal(Path.Combine(songDir, "Vocal.wav"), result.VocalPath);
        Assert.Equal(Path.Combine(songDir, "Instrumental.wav"), result.InstrumentalPath);

        // Final dosyalar şarkı klasöründe, temps dışında.
        Assert.True(File.Exists(result.VocalPath));
        Assert.True(File.Exists(result.InstrumentalPath));
        Assert.Equal("DEEFFECT-DRY-VOCALS", Text(result.VocalPath!));
        Assert.Equal("DEMUCS-INSTRUMENTAL", Text(result.InstrumentalPath!));

        // Her adım kendi dosyasıyla temps altında.
        var temps = Path.Combine(songDir, "temps");
        Assert.True(File.Exists(Path.Combine(temps, "01 - Demucs4 HT.wav")));
        Assert.True(File.Exists(Path.Combine(temps, "01 - Demucs4 HT (instrumental).wav")));
        Assert.True(File.Exists(Path.Combine(temps, "02 - DeEffect vocals by gilliaan.wav")));
        Assert.DoesNotContain(Directory.EnumerateFiles(songDir).Select(Path.GetFileName), n => n!.StartsWith("01 - ") || n.StartsWith("02 - "));

        // Model seçenekleri ve sıra API'ye doğru gider.
        Assert.Equal([20, 138], fake.CreatedRequests.Select(r => r.Step.SepType));
        Assert.Equal("2", fake.CreatedRequests[0].Step.AddOptions["add_opt1"]);
        Assert.Equal("DEMUCS-VOCALS", Text(fake.CreatedRequests[1].InputPath));
    }

    [Fact]
    public async Task FlacFormat_IsSentAndValidated_AndFinalFilesUseFlacExtension()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var input = Input("src");

        var result = await runner.RunAsync(input, Settings(), CustomPreset(flac: true), _ => { }, _ => { }, CancellationToken.None);

        var songDir = Path.Combine(_out, "Fist Bump");
        Assert.Equal(Path.Combine(songDir, "Vocal.flac"), result.VocalPath);
        Assert.Equal(Path.Combine(songDir, "Instrumental.flac"), result.InstrumentalPath);
        Assert.True(PipelineRunner.IsValidAudio(result.VocalPath, 2));
        Assert.True(PipelineRunner.IsValidAudio(result.InstrumentalPath, 2));
        Assert.True(File.Exists(Path.Combine(songDir, "temps", "01 - Demucs4 HT.flac")));
        Assert.True(File.Exists(Path.Combine(songDir, "temps", "02 - DeEffect vocals by gilliaan.flac")));
        Assert.All(fake.CreatedRequests, r => Assert.Equal(2, r.Step.OutputFormat));
    }

    [Fact]
    public async Task SameSongName_DoesNotOverwrite_AddsNumberToFolder()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var first = Input("a", "Fist Bump.mp3");
        var second = Input("b", "Fist Bump.mp3");

        var r1 = await runner.RunAsync(first, Settings(), CustomPreset(), _ => { }, _ => { }, CancellationToken.None);
        var r2 = await runner.RunAsync(second, Settings(), CustomPreset(), _ => { }, _ => { }, CancellationToken.None);

        Assert.Equal(Path.Combine(_out, "Fist Bump"), r1.SongFolder);
        Assert.Equal(Path.Combine(_out, "Fist Bump (2)"), r2.SongFolder);
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump", "Vocal.wav")));
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump (2)", "Vocal.wav")));
    }

    [Fact]
    public async Task LegacyFlatOutputs_AreNotOverwrittenOrRemoved()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var input = Input("src");
        Directory.CreateDirectory(_out);
        var oldVocal = Path.Combine(_out, "Fist Bump - Vocal.wav");
        var oldInst = Path.Combine(_out, "Fist Bump - Instrumental.wav");
        File.WriteAllText(oldVocal, "old-vocal");
        File.WriteAllText(oldInst, "old-instrumental");

        var result = await runner.RunAsync(input, Settings(), CustomPreset(), _ => { }, _ => { }, CancellationToken.None);

        Assert.Equal("old-vocal", File.ReadAllText(oldVocal));
        Assert.Equal("old-instrumental", File.ReadAllText(oldInst));
        Assert.Equal(Path.Combine(_out, "Fist Bump"), result.SongFolder);
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump", "Vocal.wav")));
    }

    [Fact]
    public async Task CleanTempsAfterRunOption_RemovesOnlyTemps()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var input = Input("src");

        var result = await runner.RunAsync(input, Settings(cleanTemps: true), CustomPreset(), _ => { }, _ => { }, CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(result.SongFolder!, "temps")));
        Assert.True(File.Exists(result.VocalPath));
        Assert.True(File.Exists(result.InstrumentalPath));
    }

    [Fact]
    public async Task MvsepPresetId_IsSentAsPresetId_AndOutputsGoToSongFolder()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var input = Input("src");
        var preset = new Preset { Name = "MVSep karaoke", MvsepPresetId = 2221 };

        var result = await runner.RunAsync(input, Settings(), preset, _ => { }, _ => { }, CancellationToken.None);

        var request = Assert.Single(fake.CreatedRequests);
        Assert.Equal(2221, request.PresetId);
        var songDir = Path.Combine(_out, "Fist Bump");
        Assert.Equal(songDir, result.SongFolder);
        Assert.True(File.Exists(Path.Combine(songDir, "Vocal.wav")));
        Assert.True(File.Exists(Path.Combine(songDir, "Instrumental.wav")));
    }

    [Fact]
    public async Task Resume_UsesSameSongFolder_AndDoesNotCreateSecondFolder()
    {
        var fake = new FakeMvsepApi();
        fake.FailCreateForSepTypes.Add(138);
        var runner = new PipelineRunner(fake, _work);
        var input = Input("src");
        var preset = CustomPreset();

        await Assert.ThrowsAsync<PipelineStageException>(() =>
            runner.RunAsync(input, Settings(), preset, _ => { }, _ => { }, CancellationToken.None));
        fake.FailCreateForSepTypes.Clear();
        var result = await runner.RunAsync(input, Settings(), preset, _ => { }, _ => { }, CancellationToken.None);

        Assert.Equal(Path.Combine(_out, "Fist Bump"), result.SongFolder);
        Assert.False(Directory.Exists(Path.Combine(_out, "Fist Bump (2)")));
        Assert.Equal(1, fake.CreatedCount(20));
    }
}
