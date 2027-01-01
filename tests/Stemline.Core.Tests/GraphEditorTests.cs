using System.Text.Json.Nodes;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

/// <summary>Grafik editörü çekirdek kuralları: ekleme/silme, port eşleme, doğrulama ve JSON round-trip.</summary>
public sealed class GraphEditorTests
{
    private const string Graph = """
    {
      "name": "Editor sample",
      "graph": {
        "version": 1,
        "nodes": {
          "i": { "type": "input", "params": {} },
          "a": { "type": "algorithm", "params": { "render_id": 10, "options": { "model_type": "1" } } },
          "e": { "type": "ensemble", "params": { "inputs": 2, "weights": "1 1", "mode": "avg_wave" } },
          "o1": { "type": "output", "params": { "label": "vocals", "output_format": 2 } },
          "o2": { "type": "output", "params": { "label": "instrumental" } }
        },
        "edges": [
          { "from": ["i", "out"], "to": ["a", "in"] },
          { "from": ["a", "vocals"], "to": ["e", "in1"] },
          { "from": ["a", "other"], "to": ["e", "in2"] },
          { "from": ["e", "out"], "to": ["o1", "in"] },
          { "from": ["a", "vocals"], "to": ["o2", "in"] }
        ]
      }
    }
    """;

    private const string ModelsJson = """
    [
      { "render_id": 10, "name": "Model Ten", "algorithm_group": { "name": "Vocals / Instrumental" },
        "outputs": "{\"vocals\":\"Vocals\",\"other\":\"Other\"}",
        "algorithm_fields": [ { "name": "add_opt1", "text": "Vocal model type", "server_key": "model_type", "options": "{\"1\":\"One\"}", "default_key": "1" } ] }
    ]
    """;

    private static IReadOnlyList<AlgorithmModel> Models => ModelCatalog.Parse(ModelsJson);

    [Fact]
    public void Import_AssignsPositions_WhenMissing_AndPreservesOutputFormat()
    {
        var preset = PresetStore.ImportJson(Graph, Models);
        var graph = preset.Graph!;
        Assert.All(graph.Nodes, n => Assert.True(n.Pos is { Count: >= 2 }));
        Assert.Equal(2, graph.OutputNodes.First(o => o.Label == "vocals").OutputFormat);

        var exported = PresetStore.ExportJson(preset, Models);
        var root = JsonNode.Parse(exported)!;
        Assert.Equal(2, root["graph"]!["nodes"]!["o1"]!["params"]!["output_format"]!.GetValue<int>());
        var reimported = PresetStore.ImportJson(exported, Models);
        Assert.Equal(preset.Signature, reimported.Signature);
        Assert.Equal([.. graph.Nodes.Select(n => n.Pos)], [.. reimported.Graph!.Nodes.Select(n => n.Pos)]);
    }

    [Fact]
    public void RoundTrip_UntouchedSample_IsStructurallyEqual()
    {
        const string sample = """
        {
          "name": "Round trip",
          "graph": {
            "version": 1,
            "nodes": {
              "n1": { "type": "input", "pos": [40, 200], "params": {} },
              "n2": { "type": "algorithm", "pos": [320, 80], "params": { "render_id": 10, "options": { "model_type": "1" } } },
              "n3": { "type": "output", "pos": [960, 180], "params": { "label": "vocals", "output_format": 2 } }
            },
            "edges": [
              { "from": ["n1", "out"], "to": ["n2", "in"] },
              { "from": ["n2", "vocals"], "to": ["n3", "in"] }
            ]
          }
        }
        """;
        var preset = PresetStore.ImportJson(sample, Models);
        var exported = PresetStore.ExportJson(preset, Models);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(sample)!, JsonNode.Parse(exported)!));
    }

    [Fact]
    public void AddDeleteNodes_AndTryConnect_KeepGraphConsistent()
    {
        var graph = PresetStore.ImportJson(Graph, Models).Graph!;
        var added = graph.AddNode(GraphNodeType.Algorithm, 500, 500, Models);
        Assert.Equal(10, added.RenderId);
        Assert.DoesNotContain(added.Id, new[] { "i", "a", "e", "o1", "o2" });

        // Input çıkışı yeni algoritmaya bağlanır; aynı bağlantı ve aynı hedefe ikinci bağlantı reddedilir.
        Assert.True(graph.TryConnect("i", "out", added.Id, "in", Models, out _));
        Assert.False(graph.TryConnect("i", "out", added.Id, "in", Models, out var duplicate));
        Assert.False(string.IsNullOrWhiteSpace(duplicate));
        Assert.False(graph.TryConnect("i", "out", added.Id, "in", Models, out _));

        var ensemble = graph.AddNode(GraphNodeType.Ensemble, 700, 500, Models);
        Assert.Equal(2, ensemble.Inputs);
        Assert.Equal("avg_wave", ensemble.Mode);
        Assert.Equal("1 1", ensemble.Weights);
        Assert.True(graph.TryConnect("i", "out", ensemble.Id, "in1", Models, out _));
        Assert.True(graph.TryConnect(added.Id, "vocals", ensemble.Id, "in2", Models, out _));
        // Aynı çıkış aynı düğüme ikinci kez bağlanamaz.
        Assert.False(graph.TryConnect("i", "out", ensemble.Id, "in2", Models, out var fanOut));
        Assert.False(string.IsNullOrWhiteSpace(fanOut));

        // Geçersiz port ve kendine bağlantı reddedilir.
        Assert.False(graph.TryConnect("i", "out", added.Id, "in9", Models, out _));
        Assert.False(graph.TryConnect(added.Id, "vocals", added.Id, "in", Models, out _));

        // Düğüm silme, düğüme bağlı kenarları da siler; Input korunur.
        var edgesBefore = graph.Edges.Count;
        Assert.Equal(2, graph.DeleteNodes([added.Id, ensemble.Id, "i"]));
        Assert.Contains(graph.Nodes, n => n.Id == "i");
        Assert.DoesNotContain(graph.Nodes, n => n.Id == added.Id || n.Id == ensemble.Id);
        Assert.Equal(edgesBefore - 3, graph.Edges.Count);
    }

    [Fact]
    public void PortMapping_FollowsNodeTypeAndModelOutputs()
    {
        var models = Models;
        var input = new PresetGraphNode { Id = "i", Type = GraphNodeType.Input };
        var alg = new PresetGraphNode { Id = "a", Type = GraphNodeType.Algorithm, RenderId = 10 };
        var unknown = new PresetGraphNode { Id = "u", Type = GraphNodeType.Algorithm, RenderId = 999 };
        var ensemble = new PresetGraphNode { Id = "e", Type = GraphNodeType.Ensemble, Inputs = 3 };
        var output = new PresetGraphNode { Id = "o", Type = GraphNodeType.Output, Label = "vocals" };

        Assert.Empty(PresetGraph.InputPortsFor(input));
        Assert.Equal(["out"], PresetGraph.OutputPortsFor(input, models));
        Assert.Equal(["in"], PresetGraph.InputPortsFor(alg));
        Assert.Equal(["vocals", "other"], PresetGraph.OutputPortsFor(alg, models));
        Assert.Equal(["vocals", "instrum", "other"], PresetGraph.OutputPortsFor(unknown, models));
        Assert.Equal(["in1", "in2", "in3"], PresetGraph.InputPortsFor(ensemble));
        Assert.Equal(["out"], PresetGraph.OutputPortsFor(ensemble, models));
        Assert.Equal(["in"], PresetGraph.InputPortsFor(output));
        Assert.Empty(PresetGraph.OutputPortsFor(output, models));
    }

    [Fact]
    public void GetIssues_ReportsAllValidationRules_PerNode()
    {
        // Geçerli örnek: sorun yok.
        var valid = PresetStore.ImportJson(Graph, Models).Graph!;
        Assert.Empty(valid.GetIssues(Models));

        // Ensemble 2'den az giriş + geçersiz ağırlık.
        var tooFew = PresetStore.ImportJson(Graph, Models).Graph!;
        var ens = tooFew.Node("e")!;
        ens.Inputs = 1;
        ens.Weights = "1";
        var issues = tooFew.GetIssues(Models);
        Assert.Contains(issues, i => i.NodeId == "e" && i.Message.Contains("2 inputs", StringComparison.OrdinalIgnoreCase));

        var badWeight = PresetStore.ImportJson(Graph, Models).Graph!;
        badWeight.Node("e")!.Weights = "abc";
        Assert.Contains(badWeight.GetIssues(Models), i => i.NodeId == "e");

        // Boş/çift etiket.
        var labels = PresetStore.ImportJson(Graph, Models).Graph!;
        labels.Node("o2")!.Label = "vocals";
        Assert.Contains(labels.GetIssues(Models), i => i.NodeId == "o1" && i.Message.Contains("more than once", StringComparison.OrdinalIgnoreCase));
        labels.Node("o2")!.Label = " ";
        Assert.Contains(labels.GetIssues(Models), i => i.NodeId == "o2");

        // Eksik port.
        var missing = PresetStore.ImportJson(Graph, Models).Graph!;
        missing.Edges.RemoveAll(e => e.ToNode == "e" && e.ToPort == "in2");
        Assert.Contains(missing.GetIssues(Models), i => i.NodeId == "e" && i.Message.Contains("in2", StringComparison.OrdinalIgnoreCase));

        // Çift bağlantı / aynı çıkıştan aynı düğüme iki bağlantı.
        var duplicate = PresetStore.ImportJson(Graph, Models).Graph!;
        duplicate.Edges.Add(new PresetGraphEdge { FromNode = "a", FromPort = "vocals", ToNode = "e", ToPort = "in1" });
        Assert.Contains(duplicate.GetIssues(Models), i => i.NodeId == "e");

        // Döngü.
        var cycle = PresetStore.ImportJson(Graph, Models).Graph!;
        cycle.Edges.Add(new PresetGraphEdge { FromNode = "a", FromPort = "other", ToNode = "a", ToPort = "in" });
        // Aynı düğüme döngü kenarı: düğüm hedefli hata verir.
        Assert.Contains(cycle.GetIssues(Models), i => i.NodeId == "a");

        // Output formatı 2 doğrulamayı bozmaz.
        Assert.Equal(2, valid.Node("o1")!.OutputFormat);
    }

    [Fact]
    public void GetIssues_ReportsCyclesAndMissingInputOutput()
    {
        var graph = new PresetGraph();
        graph.Nodes.Add(new PresetGraphNode { Id = "a", Type = GraphNodeType.Algorithm, RenderId = 10 });
        graph.Nodes.Add(new PresetGraphNode { Id = "b", Type = GraphNodeType.Algorithm, RenderId = 10 });
        graph.Edges.Add(new PresetGraphEdge { FromNode = "a", FromPort = "vocals", ToNode = "b", ToPort = "in" });
        graph.Edges.Add(new PresetGraphEdge { FromNode = "b", FromPort = "vocals", ToNode = "a", ToPort = "in" });
        var issues = graph.GetIssues(Models);
        Assert.Contains(issues, i => i.NodeId == "a" && i.Message.Contains("cycle", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.NodeId == "b" && i.Message.Contains("cycle", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.IsGlobal && i.Message.Contains("Input", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.IsGlobal && i.Message.Contains("Output", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UpdateGraph_ConvertsLinearPresetInPlace()
    {
        var lib = new PresetLibrary { Presets = [Preset.Default], Slots = Enumerable.Repeat<string?>(null, PresetStore.SlotCount).ToList() };
        var preset = lib.Presets[0];
        Assert.False(preset.IsGraphPreset);
        var graph = PresetGraph.FromSteps(preset.Steps, ModelCatalog.BuiltInModels);
        PresetStore.UpdateGraph(lib, preset.Id, preset.Name, graph);
        Assert.True(preset.IsGraphPreset);
        Assert.Empty(preset.Steps);
        Assert.NotNull(preset.Graph);
        Assert.Single(lib.Presets);
    }
}
