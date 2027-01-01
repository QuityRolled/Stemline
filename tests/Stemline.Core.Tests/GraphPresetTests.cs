using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

/// <summary>MVSep web preset grafiği: içe/dışa aktarma, round-trip, hata mesajları ve graf yürütme.</summary>
public sealed class GraphPresetTests : IDisposable
{
    private const string SampleGraph = """
    {
     "name": "Ensemble vocals + instrumental (124-bands weighted) (copy)",
     "graph": {
      "version": 1,
      "nodes": {
       "n2": { "type": "input", "pos": [40, 300], "params": {} },
       "n3": { "type": "algorithm", "pos": [320, 80], "params": { "render_id": 40, "options": { "model_type": "171" } } },
       "n4": { "type": "algorithm", "pos": [320, 300], "params": { "render_id": 46, "options": [] } },
       "n5": { "type": "algorithm", "pos": [320, 520], "params": { "render_id": 48, "options": { "model_type": "11" } } },
       "n6": { "type": "ensemble", "pos": [680, 180], "params": { "inputs": 3, "weights": "2 1 1", "mode": "avg_wave" } },
       "n7": { "type": "output", "pos": [960, 180], "params": { "label": "instrumental" } },
       "n8": { "type": "ensemble", "pos": [680, 440], "params": { "inputs": 3, "weights": "2 1 1", "mode": "avg_wave" } },
       "n9": { "type": "output", "pos": [960, 440], "params": { "label": "vocals" } }
      },
      "edges": [
       {"from": ["n2", "out"], "to": ["n3", "in"]},
       {"from": ["n2", "out"], "to": ["n4", "in"]},
       {"from": ["n2", "out"], "to": ["n5", "in"]},
       {"from": ["n3", "vocals"], "to": ["n8", "in1"]},
       {"from": ["n3", "instrum"], "to": ["n6", "in1"]},
       {"from": ["n4", "vocals"], "to": ["n8", "in2"]},
       {"from": ["n4", "other"], "to": ["n6", "in2"]},
       {"from": ["n5", "vocals"], "to": ["n8", "in3"]},
       {"from": ["n5", "other"], "to": ["n6", "in3"]},
       {"from": ["n6", "out"], "to": ["n7", "in"]},
       {"from": ["n8", "out"], "to": ["n9", "in"]}
      ]
     }
    }
    """;

    private const string ModelsJson = """
    [
      {
        "render_id": 40, "name": "BS Roformer", "algorithm_group": { "name": "Vocals / Instrumental" },
        "outputs": "{\"vocals\":\"Vocals\",\"other\":\"Other\"}",
        "algorithm_fields": [ { "name": "add_opt1", "text": "Vocal model type", "server_key": "model_type", "options": "{\"171\":\"124 bands\"}", "default_key": "3" } ]
      },
      {
        "render_id": 46, "name": "SCNet", "algorithm_group": { "name": "Vocals / Instrumental" },
        "outputs": "{\"vocals\":\"Vocals\",\"other\":\"Other\"}",
        "algorithm_fields": [ { "name": "add_opt1", "text": "Vocal model type", "server_key": "model_type", "options": "{\"0\":\"SCNet\"}", "default_key": "0" } ]
      },
      {
        "render_id": 48, "name": "MelBand Roformer", "algorithm_group": { "name": "Vocals / Instrumental" },
        "outputs": "{\"vocals\":\"Vocals\",\"other\":\"Other\"}",
        "algorithm_fields": [ { "name": "add_opt1", "text": "Vocal model type", "server_key": "model_type", "options": "{\"11\":\"ver 2024.08\"}", "default_key": "0" } ]
      }
    ]
    """;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "stemline-graph-" + Guid.NewGuid().ToString("N"));
    private readonly string _work;
    private readonly string _out;
    private readonly IReadOnlyList<AlgorithmModel> _models;

    public GraphPresetTests()
    {
        L.Language = AppLanguage.English;
        _work = Path.Combine(_root, "work");
        _out = Path.Combine(_root, "out");
        Directory.CreateDirectory(_root);
        _models = ModelCatalog.Parse(ModelsJson);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Input(string name = "Fist Bump.mp3")
    {
        var path = Path.Combine(_root, name);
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

    private static short PcmSample(string path) => BinaryPrimitives.ReadInt16LittleEndian(File.ReadAllBytes(path).AsSpan(44, 2));

    [Fact]
    public void SampleGraph_Import_Export_Import_RoundTrip_IsEquivalent()
    {
        var imported = PresetStore.ImportJson(SampleGraph, _models);
        Assert.Equal("Ensemble vocals + instrumental (124-bands weighted) (copy)", imported.Name);
        Assert.True(imported.IsGraphPreset);
        Assert.False(imported.IsMvsepPreset);
        Assert.Equal(AppLanguage.English, L.Language);

        var graph = imported.Graph!;
        Assert.Equal(8, graph.Nodes.Count);
        Assert.Equal(11, graph.Edges.Count);
        Assert.Equal([40, 46, 48], graph.AlgorithmNodes.Select(n => n.RenderId));
        Assert.Equal(["BS Roformer", "SCNet", "MelBand Roformer"], graph.AlgorithmNodes.Select(n => n.ModelName));
        Assert.Equal(["instrumental", "vocals"], graph.OutputNodes.Select(n => n.Label));

        // Dışa aktarım dosyası özgün MVSep grafiğiyle aynı yapıda olmalı.
        var exported = PresetStore.ExportJson(imported, _models);
        var originalNode = JsonNode.Parse(SampleGraph)!;
        var exportedNode = JsonNode.Parse(exported)!;
        Assert.True(JsonNode.DeepEquals(originalNode, exportedNode), "Exported MVSep graph differs from the source sample.");

        // Aynı dosya yeniden içe aktarıldığında eşdeğer grafik oluşmalı.
        var reimported = PresetStore.ImportJson(exported, _models);
        Assert.Equal(imported.Name, reimported.Name);
        Assert.Equal(imported.Signature, reimported.Signature);
        Assert.Equal(8, reimported.Graph!.Nodes.Count);
        Assert.Equal(11, reimported.Graph.Edges.Count);
        foreach (var pair in graph.Nodes.Zip(reimported.Graph.Nodes))
        {
            Assert.Equal(pair.First.Id, pair.Second.Id);
            Assert.Equal(pair.First.Type, pair.Second.Type);
            Assert.Equal(pair.First.RenderId, pair.Second.RenderId);
            Assert.Equal(pair.First.Options.OrderBy(k => k.Key), pair.Second.Options.OrderBy(k => k.Key));
            Assert.Equal(pair.First.Inputs, pair.Second.Inputs);
            Assert.Equal(pair.First.Weights, pair.Second.Weights);
            Assert.Equal(pair.First.Mode, pair.Second.Mode);
            Assert.Equal(pair.First.Label, pair.Second.Label);
            Assert.Equal(pair.First.Pos, pair.Second.Pos);
        }
        foreach (var pair in graph.Edges.Zip(reimported.Graph.Edges))
        {
            Assert.Equal(pair.First.FromNode, pair.Second.FromNode);
            Assert.Equal(pair.First.FromPort, pair.Second.FromPort);
            Assert.Equal(pair.First.ToNode, pair.Second.ToNode);
            Assert.Equal(pair.First.ToPort, pair.Second.ToPort);
        }
    }

    [Fact]
    public void SampleGraph_ExportWithoutCatalog_KeepsRawMvsepOptionKeys()
    {
        var imported = PresetStore.ImportJson(SampleGraph);
        Assert.Empty(imported.Graph!.AlgorithmNodes.First().ModelName);
        var exported = PresetStore.ExportJson(imported);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(SampleGraph)!, JsonNode.Parse(exported)!));
    }

    [Fact]
    public async Task SampleGraph_RunsParallelBranches_AndEnsemblesIntoLabeledOutputs()
    {
        var fake = new FakeMvsepApi { PcmAudio = true };
        var runner = new PipelineRunner(fake, _work, _models);
        var input = Input();
        var preset = PresetStore.ImportJson(SampleGraph, _models);
        var logs = new List<string>();

        var result = await runner.RunAsync(input, Settings(), preset, _ => { }, logs.Add, CancellationToken.None);

        var songDir = Path.Combine(_out, "Fist Bump");
        Assert.True(result.Success);
        Assert.Equal(songDir, result.SongFolder);

        // Output düğümleri label'ıyla şarkı klasörüne yazılır.
        var vocals = Path.Combine(songDir, "vocals.wav");
        var instrumental = Path.Combine(songDir, "instrumental.wav");
        Assert.True(File.Exists(vocals));
        Assert.True(File.Exists(instrumental));
        Assert.Equal(vocals, result.VocalPath);
        Assert.Equal(instrumental, result.InstrumentalPath);

        // Ağırlıklı ortalama (2 1 1): her iki ensemble da doğru örnek değerini verir.
        // n3(40): vocals=4001, instrum=4002; n4(46): vocals=4601, other=4602; n5(48): vocals=4801, other=4802.
        Assert.Equal(4351, PcmSample(vocals));
        Assert.Equal(4352, PcmSample(instrumental));
        Assert.True(PipelineRunner.IsValidWav(vocals));
        Assert.True(PipelineRunner.IsValidWav(instrumental));

        // Ara algorithm ve ensemble çıktıları temps\NN - <ad>.<uzantı> düzeninde kalır.
        var temps = Path.Combine(songDir, "temps");
        var tempFiles = Directory.EnumerateFiles(temps).Select(Path.GetFileName).ToList();
        Assert.Contains("01 - BS Roformer.wav", tempFiles);
        Assert.Contains("01 - BS Roformer (instrumental).wav", tempFiles);
        Assert.Contains("02 - SCNet.wav", tempFiles);
        Assert.Contains("02 - SCNet (other).wav", tempFiles);
        Assert.Contains("03 - MelBand Roformer.wav", tempFiles);
        Assert.Contains("03 - MelBand Roformer (other).wav", tempFiles);
        Assert.Contains("01 - ensemble - instrumental.wav", tempFiles);
        Assert.Contains("02 - ensemble - vocals.wav", tempFiles);
        Assert.DoesNotContain(Directory.EnumerateFiles(songDir).Select(Path.GetFileName), n => n!.StartsWith("01 - ") || n.StartsWith("02 - "));

        // 3 paralel algorithm işi; MVSep seçenekleri add_opt1 olarak gönderilir.
        Assert.Equal([40, 46, 48], fake.CreatedRequests.Select(r => r.Step.SepType));
        Assert.Equal("171", fake.CreatedRequests[0].Step.AddOptions["add_opt1"]);
        Assert.Empty(fake.CreatedRequests[1].Step.AddOptions);
        Assert.Equal("11", fake.CreatedRequests[2].Step.AddOptions["add_opt1"]);
        Assert.All(fake.CreatedRequests, r => Assert.Equal(input, r.InputPath));
        Assert.DoesNotContain(logs, l => l.Contains("super-secret-token-123"));
        Assert.Contains(logs, l => l.Contains("Output saved (instrumental)"));
        Assert.Contains(logs, l => l.Contains("Output saved (vocals)"));
    }

    [Fact]
    public async Task ExportedLinearPreset_CanBeImportedAndRunAsGraph()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work, ModelCatalog.BuiltInModels);
        var input = Input();
        var linear = new Preset
        {
            Name = "Two step",
            Steps =
            {
                new PresetStep { ModelId = 20, ModelName = "Demucs4 HT", Options = new Dictionary<string, string> { ["add_opt1"] = "0" } },
                new PresetStep { ModelId = 138, ModelName = "DeEffect vocals by gilliaan" },
            },
        };

        var exported = PresetStore.ExportJson(linear, ModelCatalog.BuiltInModels);
        var graphPreset = PresetStore.ImportJson(exported, ModelCatalog.BuiltInModels);
        Assert.True(graphPreset.IsGraphPreset);

        var result = await runner.RunAsync(input, Settings(), graphPreset, _ => { }, _ => { }, CancellationToken.None);

        var songDir = Path.Combine(_out, "Fist Bump");
        Assert.Equal(Path.Combine(songDir, "Vocal.wav"), result.VocalPath);
        Assert.Equal(Path.Combine(songDir, "Instrumental.wav"), result.InstrumentalPath);
        Assert.Equal("DEEFFECT-DRY-VOCALS", Text(result.VocalPath!));
        Assert.Equal("DEMUCS-INSTRUMENTAL", Text(result.InstrumentalPath!));
        Assert.Equal([20, 138], fake.CreatedRequests.Select(r => r.Step.SepType));
        Assert.Equal("0", fake.CreatedRequests[0].Step.AddOptions["add_opt1"]);
        Assert.Equal("DEMUCS-VOCALS", Text(fake.CreatedRequests[1].InputPath));
    }

    [Fact]
    public async Task GraphResume_SkipsCompletedBranches_AndReusesSongFolder()
    {
        var fake = new FakeMvsepApi { PcmAudio = true };
        fake.FailCreateForSepTypes.Add(46);
        var runner = new PipelineRunner(fake, _work, _models);
        var input = Input();
        var preset = PresetStore.ImportJson(SampleGraph, _models);

        var ex = await Assert.ThrowsAsync<PipelineStageException>(() =>
            runner.RunAsync(input, Settings(), preset, _ => { }, _ => { }, CancellationToken.None));
        Assert.Equal("n4", ex.StageId);
        Assert.True(ex.CanResume);
        Assert.Equal(1, fake.CreatedCount(40));

        fake.FailCreateForSepTypes.Clear();
        var result = await runner.RunAsync(input, Settings(), preset, _ => { }, _ => { }, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(Path.Combine(_out, "Fist Bump"), result.SongFolder);
        Assert.False(Directory.Exists(Path.Combine(_out, "Fist Bump (2)")));
        Assert.Equal(1, fake.CreatedCount(40));
        Assert.Equal(2, fake.CreatedCount(46));
        Assert.Equal(1, fake.CreatedCount(48));
        Assert.Equal(4351, PcmSample(Path.Combine(result.SongFolder!, "vocals.wav")));
        Assert.Equal(4352, PcmSample(Path.Combine(result.SongFolder!, "instrumental.wav")));
    }

    [Fact]
    public async Task GraphWithCleanTemps_RemovesOnlyTempsFolder()
    {
        var fake = new FakeMvsepApi { PcmAudio = true };
        var runner = new PipelineRunner(fake, _work, _models);
        var input = Input();
        var preset = PresetStore.ImportJson(SampleGraph, _models);

        var result = await runner.RunAsync(input, Settings(cleanTemps: true), preset, _ => { }, _ => { }, CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(result.SongFolder!, "temps")));
        Assert.True(File.Exists(Path.Combine(result.SongFolder!, "vocals.wav")));
        Assert.True(File.Exists(Path.Combine(result.SongFolder!, "instrumental.wav")));
    }

    [Theory]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "x": { "type": "magic", "params": {} } }, "edges": [] } }""", "unknown type")]
    [InlineData("""{ "name": "bad", "graph": { "version": 2, "nodes": {}, "edges": [] } }""", "version")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["a", "vocals"], "to": ["o", "in"] } ] } }""", "input node")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} } }, "edges": [] } }""", "output node")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["a", "in"] }, { "from": ["a", "vocals"], "to": ["o", "in"] }, { "from": ["i", "out"], "to": ["zzz", "in"] } ] } }""", "missing node")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["a", "in"] }, { "from": ["a", "vocals"], "to": ["o", "in"] }, { "from": ["a", "in"], "to": ["o", "in"] } ] } }""", "invalid port")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "e": { "type": "ensemble", "params": { "inputs": 2, "weights": "1 1", "mode": "avg_wave" } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["e", "in1"] }, { "from": ["e", "out"], "to": ["o", "in"] } ] } }""", "input port")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["a", "in"] }, { "from": ["a", "vocals"], "to": ["o", "in"] }, { "from": ["i", "out"], "to": ["a", "in"] } ] } }""", "already connected")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "b": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["b", "other"], "to": ["a", "in"] }, { "from": ["a", "other"], "to": ["b", "in"] }, { "from": ["a", "vocals"], "to": ["o", "in"] } ] } }""", "cycle")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "e": { "type": "ensemble", "params": { "inputs": 2, "weights": "1", "mode": "avg_wave" } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["e", "in1"] }, { "from": ["i", "out"], "to": ["e", "in2"] }, { "from": ["e", "out"], "to": ["o", "in"] } ] } }""", "weights")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "e": { "type": "ensemble", "params": { "inputs": 1, "weights": "1", "mode": "median" } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["e", "in1"] }, { "from": ["e", "out"], "to": ["o", "in"] } ] } }""", "mode")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "x": { "type": "output", "params": { "label": "vocals" } }, "y": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["a", "in"] }, { "from": ["a", "vocals"], "to": ["x", "in"] }, { "from": ["a", "other"], "to": ["y", "in"] } ] } }""", "more than one")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "options": [] } }, "o": { "type": "output", "params": { "label": "vocals" } } }, "edges": [ { "from": ["i", "out"], "to": ["a", "in"] }, { "from": ["a", "vocals"], "to": ["o", "in"] } ] } }""", "render_id")]
    [InlineData("""{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "a": { "type": "algorithm", "params": { "render_id": 20, "options": [] } }, "o": { "type": "output", "params": { "label": "../evil" } } }, "edges": [ { "from": ["i", "out"], "to": ["a", "in"] }, { "from": ["a", "vocals"], "to": ["o", "in"] } ] } }""", "valid file name")]
    public void Import_RejectsBrokenGraphs_WithClearMessage(string content, string expectedFragment)
    {
        var ex = Assert.Throws<PresetFormatException>(() => PresetStore.ImportJson(content));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
        Assert.DoesNotContain("PresetErr", ex.Message);
        Assert.Contains(expectedFragment, ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Import_RejectsUnknownNodeType_EvenWhenMessageIsLocalizedToTurkish()
    {
        L.Language = AppLanguage.Turkish;
        try
        {
            const string json = """{ "name": "bad", "graph": { "version": 1, "nodes": { "i": { "type": "input", "params": {} }, "x": { "type": "magic", "params": {} } }, "edges": [] } }""";
            var ex = Assert.Throws<PresetFormatException>(() => PresetStore.ImportJson(json));
            Assert.Contains("bilinmiyor", ex.Message, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            L.Language = AppLanguage.English;
        }
    }

    [Fact]
    public void ImportHelpText_NoLongerSaysMvsepFormatIsUnsupported()
    {
        foreach (var language in new[] { AppLanguage.English, AppLanguage.Turkish })
        {
            L.Language = language;
            var text = L.T("PresetMvsepImportHelp");
            Assert.DoesNotContain("not parsed", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("not publicly documented", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("çözümlenmez", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("belgelenmediği", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(language == AppLanguage.English ? "graph" : "grafi", text, StringComparison.OrdinalIgnoreCase);
        }
        L.Language = AppLanguage.English;
    }
}
