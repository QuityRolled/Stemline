using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Stemline.Core;

/// <summary>MVSep preset grafiğindeki düğüm tipleri.</summary>
public static class GraphNodeType
{
    public const string Input = "input";
    public const string Algorithm = "algorithm";
    public const string Ensemble = "ensemble";
    public const string Output = "output";

    public static bool IsKnown(string? type) =>
        type is Input or Algorithm or Ensemble or Output;
}

/// <summary>Graf içindeki tek düğüm. Parametreler MVSep grafiğindeki adlarıyla saklanır.</summary>
public sealed class PresetGraphNode
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";

    /// <summary>Editör yerleşimi; çalışmayı etkilemez.</summary>
    public List<double>? Pos { get; set; }

    // algorithm
    public int RenderId { get; set; }
    public string ModelName { get; set; } = "";

    /// <summary>MVSep'ten gelen ham seçenekler (ör. model_type = 171) veya Stemline add_optN anahtarları.</summary>
    public Dictionary<string, string> Options { get; set; } = [];
    public int OutputFormat { get; set; } = Chain.OutputFormatWav16;

    // ensemble
    public int Inputs { get; set; }
    public string Weights { get; set; } = "";
    public string Mode { get; set; } = "";

    // output
    public string Label { get; set; } = "";

    public PresetGraphNode Clone() => new()
    {
        Id = Id,
        Type = Type,
        Pos = Pos == null ? null : [.. Pos],
        RenderId = RenderId,
        ModelName = ModelName,
        Options = new Dictionary<string, string>(Options),
        OutputFormat = PresetStep.NormalizeFormat(OutputFormat),
        Inputs = Inputs,
        Weights = Weights,
        Mode = Mode,
        Label = Label,
    };
}

public sealed class PresetGraphEdge
{
    public string FromNode { get; set; } = "";
    public string FromPort { get; set; } = "";
    public string ToNode { get; set; } = "";
    public string ToPort { get; set; } = "";

    public PresetGraphEdge Clone() => new()
    {
        FromNode = FromNode,
        FromPort = FromPort,
        ToNode = ToNode,
        ToPort = ToPort,
    };
}

/// <summary>MVSep web preset grafiği: input → algorithm/ensemble dalları → output.</summary>
public sealed record GraphIssue(string NodeId, string Message, bool IsGlobal = false);

public sealed class PresetGraph
{
    public const int SupportedVersion = 1;
    public const string EnsembleModeAverage = "avg_wave";

    public int Version { get; set; } = SupportedVersion;
    public List<PresetGraphNode> Nodes { get; set; } = [];
    public List<PresetGraphEdge> Edges { get; set; } = [];

    public PresetGraph Clone() => new()
    {
        Version = Version,
        Nodes = Nodes.Select(n => n.Clone()).ToList(),
        Edges = Edges.Select(e => e.Clone()).ToList(),
    };

    public IEnumerable<PresetGraphNode> AlgorithmNodes => Nodes.Where(n => n.Type == GraphNodeType.Algorithm);
    public IEnumerable<PresetGraphNode> OutputNodes => Nodes.Where(n => n.Type == GraphNodeType.Output);
    public IEnumerable<PresetGraphNode> EnsembleNodes => Nodes.Where(n => n.Type == GraphNodeType.Ensemble);

    public PresetGraphNode? Node(string? id) => Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>input dışındaki düğümleri bağımlılık sırasına göre döndürür.</summary>
    public List<PresetGraphNode> ExecutionOrder()
    {
        var nonInput = Nodes.Where(n => n.Type != GraphNodeType.Input).ToList();
        var ids = new HashSet<string>(nonInput.Select(n => n.Id));
        var indegree = nonInput.ToDictionary(n => n.Id, _ => 0);
        var outgoing = nonInput.ToDictionary(n => n.Id, _ => new List<string>());

        foreach (var e in Edges)
        {
            if (!ids.Contains(e.FromNode) || !ids.Contains(e.ToNode)) continue;
            outgoing[e.FromNode].Add(e.ToNode);
            indegree[e.ToNode]++;
        }

        var order = new List<PresetGraphNode>();
        var ready = new List<PresetGraphNode>(nonInput.Where(n => indegree[n.Id] == 0));
        while (ready.Count > 0)
        {
            var node = ready[0];
            ready.RemoveAt(0);
            order.Add(node);
            foreach (var next in outgoing[node.Id])
            {
                if (--indegree[next] == 0)
                {
                    // Kararlı sıra için düğüm listesindeki konuma göre ekle.
                    var nextNode = nonInput.First(n => n.Id == next);
                    ready.Add(nextNode);
                    ready.Sort((a, b) => nonInput.IndexOf(a).CompareTo(nonInput.IndexOf(b)));
                }
            }
        }

        return order;
    }

    /// <summary>Grafı doğrular; hatalı düğüm/port/bağlantıda anlaşılır bir mesaj fırlatır.</summary>
    public void Validate()
    {
        if (Version != SupportedVersion)
            throw new PresetFormatException(L.F("PresetErrGraphVersion", Version));
        if (Nodes == null || Nodes.Count == 0)
            throw new PresetFormatException(L.T("PresetErrInvalid"));

        var byId = new Dictionary<string, PresetGraphNode>(StringComparer.Ordinal);
        foreach (var node in Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
                throw new PresetFormatException(L.T("PresetErrGraphNodeId"));
            if (!byId.TryAdd(node.Id, node))
                throw new PresetFormatException(L.F("PresetErrGraphDuplicateNode", node.Id));
            if (!GraphNodeType.IsKnown(node.Type))
                throw new PresetFormatException(L.F("PresetErrGraphNodeType", node.Id, node.Type ?? ""));
            node.Options ??= [];

            switch (node.Type)
            {
                case GraphNodeType.Algorithm:
                    if (node.RenderId <= 0)
                        throw new PresetFormatException(L.F("PresetErrGraphAlgModel", node.Id));
                    break;
                case GraphNodeType.Ensemble:
                    if (node.Inputs < 1 || node.Inputs > 16)
                        throw new PresetFormatException(L.F("PresetErrGraphEnsembleInputs", node.Id));
                    var weights = ParseWeights(node.Weights);
                    if (weights.Count != node.Inputs || weights.Any(w => double.IsNaN(w) || double.IsInfinity(w)))
                        throw new PresetFormatException(L.F("PresetErrGraphEnsembleWeights", node.Id, node.Inputs, weights.Count));
                    if (weights.Sum() == 0)
                        throw new PresetFormatException(L.F("PresetErrGraphEnsembleWeights", node.Id, node.Inputs, weights.Count));
                    var mode = string.IsNullOrWhiteSpace(node.Mode) ? EnsembleModeAverage : node.Mode.Trim();
                    if (!string.Equals(mode, EnsembleModeAverage, StringComparison.OrdinalIgnoreCase))
                        throw new PresetFormatException(L.F("PresetErrGraphEnsembleMode", node.Id, node.Mode));
                    if (node.Inputs < 2)
                        throw new PresetFormatException(L.F("PresetErrGraphEnsembleTooFew", node.Id));
                    break;
                case GraphNodeType.Output:
                    if (string.IsNullOrWhiteSpace(node.Label))
                        throw new PresetFormatException(L.F("PresetErrGraphOutputLabel", node.Id));
                    if (!IsSafeLabel(node.Label))
                        throw new PresetFormatException(L.F("PresetErrGraphOutputLabelBad", node.Label));
                    break;
            }
        }

        if (!Nodes.Any(n => n.Type == GraphNodeType.Input))
            throw new PresetFormatException(L.T("PresetErrGraphInput"));
        if (!Nodes.Any(n => n.Type == GraphNodeType.Output))
            throw new PresetFormatException(L.T("PresetErrGraphOutput"));

        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var output in OutputNodes)
        {
            if (!labels.Add(output.Label.Trim()))
                throw new PresetFormatException(L.F("PresetErrGraphOutputLabelDuplicate", output.Label));
        }

        var incoming = new Dictionary<string, Dictionary<string, PresetGraphEdge>>(StringComparer.Ordinal);
        foreach (var node in Nodes) incoming[node.Id] = new Dictionary<string, PresetGraphEdge>(StringComparer.Ordinal);

        var edgeIndex = 0;
        foreach (var edge in Edges ?? [])
        {
            edgeIndex++;
            if (edge == null || string.IsNullOrWhiteSpace(edge.FromPort) || string.IsNullOrWhiteSpace(edge.ToPort))
                throw new PresetFormatException(L.F("PresetErrGraphEdge", edgeIndex));
            if (!byId.TryGetValue(edge.FromNode, out var from))
                throw new PresetFormatException(L.F("PresetErrGraphEdgeNode", edgeIndex, edge.FromNode));
            if (!byId.TryGetValue(edge.ToNode, out var to))
                throw new PresetFormatException(L.F("PresetErrGraphEdgeNode", edgeIndex, edge.ToNode));

            // Kaynak port denetimi.
            var fromOk = from.Type switch
            {
                GraphNodeType.Input => edge.FromPort == "out",
                GraphNodeType.Ensemble => edge.FromPort == "out",
                GraphNodeType.Algorithm => !string.IsNullOrWhiteSpace(edge.FromPort) && edge.FromPort != "in",
                _ => false,
            };
            if (!fromOk)
                throw new PresetFormatException(L.F("PresetErrGraphPort", edgeIndex, from.Id, edge.FromPort));

            // Hedef port denetimi.
            var toOk = to.Type switch
            {
                GraphNodeType.Algorithm => edge.ToPort == "in",
                GraphNodeType.Output => edge.ToPort == "in",
                GraphNodeType.Ensemble => TryEnsemblePort(edge.ToPort, out var slot) && slot >= 1 && slot <= to.Inputs,
                _ => false,
            };
            if (!toOk)
                throw new PresetFormatException(L.F("PresetErrGraphPort", edgeIndex, to.Id, edge.ToPort));

            if (!incoming[to.Id].TryAdd(edge.ToPort, edge))
                throw new PresetFormatException(L.F("PresetErrGraphPortDuplicate", edgeIndex, to.Id, edge.ToPort));
        }

        foreach (var node in Nodes.Where(n => n.Type != GraphNodeType.Input))
        {
            var required = node.Type switch
            {
                GraphNodeType.Ensemble => Enumerable.Range(1, node.Inputs).Select(i => $"in{i}").ToList(),
                _ => new List<string> { "in" },
            };
            foreach (var port in required)
            {
                if (!incoming[node.Id].ContainsKey(port))
                    throw new PresetFormatException(L.F("PresetErrGraphPortMissing", node.Id, node.Id, port));
            }
        }

        if (ExecutionOrder().Count != Nodes.Count(n => n.Type != GraphNodeType.Input))
            throw new PresetFormatException(L.T("PresetErrGraphCycle"));
    }

    // ------------------------------------------------------------------
    // Grafik editörü yardımcıları
    // ------------------------------------------------------------------

    public static IReadOnlyList<string> InputPortsFor(PresetGraphNode node)
    {
        if (node.Type == GraphNodeType.Input) return [];
        if (node.Type == GraphNodeType.Ensemble)
            return Enumerable.Range(1, Math.Max(0, node.Inputs)).Select(i => $"in{i}").ToList();
        return ["in"];
    }

    public static IReadOnlyList<string> OutputPortsFor(PresetGraphNode node, IReadOnlyList<AlgorithmModel>? models = null)
    {
        switch (node.Type)
        {
            case GraphNodeType.Input:
            case GraphNodeType.Ensemble:
                return ["out"];
            case GraphNodeType.Algorithm:
                var model = models?.FirstOrDefault(m => m.RenderId == node.RenderId);
                if (model != null && model.OutputPorts.Count > 0)
                {
                    var ports = model.OutputPorts.Keys.ToList();
                    // MVSep grafikleri instrumental portunu "instrum" adıyla kullanır; model çıktısı "instrumental" ise eşleştir.
                    if (ports.Any(p => string.Equals(p, "instrumental", StringComparison.OrdinalIgnoreCase)) &&
                        !ports.Any(p => string.Equals(p, "instrum", StringComparison.OrdinalIgnoreCase)))
                        ports.Add("instrum");
                    if (ports.Any(p => string.Equals(p, "instrum", StringComparison.OrdinalIgnoreCase)) &&
                        !ports.Any(p => string.Equals(p, "instrumental", StringComparison.OrdinalIgnoreCase)))
                        ports.Add("instrumental");
                    return ports;
                }
                return ["vocals", "instrum", "other"];
            default:
                return [];
        }
    }

    /// <summary>pos alanı olmayan düğümleri türüne göre otomatik yerleştirir.</summary>
    public void AssignMissingPositions()
    {
        var algo = 0; var ens = 0; var outp = 0; var inp = 0;
        foreach (var node in Nodes)
        {
            if (node.Pos is { Count: >= 2 }) continue;
            node.Pos = node.Type switch
            {
                GraphNodeType.Input => [20, 220 + 330 * inp++],
                GraphNodeType.Algorithm => [280, 160 + 330 * algo++],
                GraphNodeType.Ensemble => [660, 160 + 330 * ens++],
                GraphNodeType.Output => [1180, 120 + 330 * outp++],
                _ => [280, 160 + 330 * algo++],
            };
        }
    }

    public string NextNodeId()
    {
        var used = new HashSet<string>(Nodes.Select(n => n.Id), StringComparer.Ordinal);
        for (var i = 1; i < 100000; i++)
        {
            var id = $"n{i}";
            if (!used.Contains(id)) return id;
        }
        return "n" + Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>Editör için yeni düğüm ekler (varsayılan parametrelerle).</summary>
    public PresetGraphNode AddNode(string type, double x, double y, IReadOnlyList<AlgorithmModel>? models = null)
    {
        var node = new PresetGraphNode { Id = NextNodeId(), Type = type, Pos = [x, y] };
        switch (type)
        {
            case GraphNodeType.Algorithm:
                var model = models?.FirstOrDefault(m => m.IsActive) ?? models?.FirstOrDefault();
                node.RenderId = model?.RenderId ?? 20;
                node.ModelName = model?.Name ?? "";
                if (model != null)
                    foreach (var field in model.Fields)
                        node.Options[field.ServerKeyOrName] = field.DefaultKey;
                node.OutputFormat = Chain.OutputFormatWav16;
                break;
            case GraphNodeType.Ensemble:
                node.Inputs = 2;
                node.Weights = "1 1";
                node.Mode = EnsembleModeAverage;
                break;
            case GraphNodeType.Output:
                var labels = new HashSet<string>(OutputNodes.Select(o => o.Label.Trim()), StringComparer.OrdinalIgnoreCase);
                node.Label = labels.Contains("vocals") ? (labels.Contains("instrumental") ? $"out{OutputNodes.Count() + 1}" : "instrumental") : "vocals";
                node.OutputFormat = Chain.OutputFormatWav16;
                break;
            case GraphNodeType.Input:
                break;
            default:
                throw new PresetFormatException(L.F("PresetErrGraphNodeType", node.Id, type));
        }
        Nodes.Add(node);
        return node;
    }

    /// <summary>Verilen düğümleri ve onlara bağlı kenarları siler; Input düğümü korunur.</summary>
    public int DeleteNodes(IEnumerable<string> ids)
    {
        var set = new HashSet<string>(ids, StringComparer.Ordinal);
        var removed = 0;
        foreach (var node in Nodes.Where(n => set.Contains(n.Id) && n.Type != GraphNodeType.Input).ToList())
        {
            Nodes.Remove(node);
            Edges.RemoveAll(e => e.FromNode == node.Id || e.ToNode == node.Id);
            removed++;
        }
        return removed;
    }

    /// <summary>İki port arasında bağlantı kurar; port/çift bağlantı hatalarını döndürür.</summary>
    public bool TryConnect(string fromNodeId, string fromPort, string toNodeId, string toPort, IReadOnlyList<AlgorithmModel>? models, out string? error)
    {
        error = null;
        var from = Node(fromNodeId);
        var to = Node(toNodeId);
        if (from == null || to == null) { error = L.T("PresetErrInvalid"); return false; }
        if (from.Id == to.Id) { error = L.T("GraphIssueSelfEdge"); return false; }
        if (!OutputPortsFor(from, models).Any(p => string.Equals(p, fromPort, StringComparison.OrdinalIgnoreCase)))
        { error = L.F("GraphIssueInvalidPort", from.Id, fromPort); return false; }
        if (!InputPortsFor(to).Any(p => string.Equals(p, toPort, StringComparison.OrdinalIgnoreCase)))
        { error = L.F("GraphIssueInvalidPort", to.Id, toPort); return false; }
        if (Edges.Any(e => e.FromNode == from.Id && string.Equals(e.FromPort, fromPort, StringComparison.OrdinalIgnoreCase) &&
                           e.ToNode == to.Id && string.Equals(e.ToPort, toPort, StringComparison.OrdinalIgnoreCase)))
        { error = L.T("GraphIssueDuplicateEdge"); return false; }
        if (Edges.Any(e => e.FromNode == from.Id && string.Equals(e.FromPort, fromPort, StringComparison.OrdinalIgnoreCase) && e.ToNode == to.Id))
        { error = L.T("GraphIssueFanOut"); return false; }
        if (Edges.Any(e => e.ToNode == to.Id && string.Equals(e.ToPort, toPort, StringComparison.OrdinalIgnoreCase)))
        { error = L.F("GraphIssuePortOccupied", toPort); return false; }
        Edges.Add(new PresetGraphEdge { FromNode = from.Id, FromPort = fromPort, ToNode = to.Id, ToPort = toPort });
        return true;
    }

    /// <summary>Editör doğrulaması: tüm hataları düğüm bazında döndürür (çalışma/aktarma engellenir).</summary>
    public List<GraphIssue> GetIssues(IReadOnlyList<AlgorithmModel>? models = null)
    {
        var issues = new List<GraphIssue>();
        void Add(string? nodeId, string message, bool global = false) => issues.Add(new GraphIssue(nodeId ?? "", message, global));

        if (Nodes == null || Nodes.Count == 0)
        {
            Add(null, L.T("PresetErrInvalid"), true);
            return issues;
        }
        var byId = new Dictionary<string, PresetGraphNode>(StringComparer.Ordinal);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id)) { Add(null, L.T("PresetErrGraphNodeId"), true); continue; }
            if (!seenIds.Add(node.Id)) { Add(node.Id, L.F("PresetErrGraphDuplicateNode", node.Id)); continue; }
            byId[node.Id] = node;
            if (!GraphNodeType.IsKnown(node.Type)) { Add(node.Id, L.F("PresetErrGraphNodeType", node.Id, node.Type ?? "")); continue; }
            switch (node.Type)
            {
                case GraphNodeType.Algorithm:
                    if (node.RenderId <= 0) Add(node.Id, L.T("GraphIssueModel"));
                    break;
                case GraphNodeType.Ensemble:
                    if (node.Inputs < 2 || node.Inputs > 16) Add(node.Id, L.T("GraphIssueEnsembleInputs"));
                    var weights = ParseWeights(node.Weights);
                    if (weights.Count != Math.Max(0, node.Inputs))
                        Add(node.Id, L.F("GraphIssueEnsembleWeights", node.Inputs, weights.Count));
                    else if (weights.Any(w => double.IsNaN(w) || double.IsInfinity(w) || w < 0))
                        Add(node.Id, L.T("GraphIssueEnsembleWeightsBad"));
                    else if (weights.Count > 0 && weights.Sum() <= 0)
                        Add(node.Id, L.T("GraphIssueEnsembleWeightSum"));
                    var mode = string.IsNullOrWhiteSpace(node.Mode) ? EnsembleModeAverage : node.Mode.Trim();
                    if (!string.Equals(mode, EnsembleModeAverage, StringComparison.OrdinalIgnoreCase))
                        Add(node.Id, L.F("GraphIssueEnsembleMode", node.Mode));
                    break;
                case GraphNodeType.Output:
                    if (string.IsNullOrWhiteSpace(node.Label)) Add(node.Id, L.T("GraphIssueLabelEmpty"));
                    else if (!IsSafeLabel(node.Label)) Add(node.Id, L.F("GraphIssueLabelBad", node.Label));
                    break;
            }
        }

        var inputNodes = Nodes.Where(n => n.Type == GraphNodeType.Input).ToList();
        if (inputNodes.Count == 0) Add(null, L.T("GraphIssueMissingInput"), true);
        else if (inputNodes.Count > 1) Add(null, L.T("GraphIssueMultipleInputs"), true);
        if (!Nodes.Any(n => n.Type == GraphNodeType.Output)) Add(null, L.T("GraphIssueMissingOutput"), true);

        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dupLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var output in OutputNodes)
        {
            var label = (output.Label ?? "").Trim();
            if (label.Length == 0) continue;
            if (!labels.Add(label)) dupLabels.Add(label);
        }
        foreach (var output in OutputNodes.Where(o => dupLabels.Contains((o.Label ?? "").Trim())))
            Add(output.Id, L.F("GraphIssueLabelDuplicate", output.Label));

        var incoming = new Dictionary<string, Dictionary<string, PresetGraphEdge>>(StringComparer.Ordinal);
        foreach (var node in Nodes) incoming[node.Id] = new Dictionary<string, PresetGraphEdge>(StringComparer.Ordinal);
        var index = 0;
        var seenEdges = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edge in Edges ?? [])
        {
            index++;
            if (edge == null || string.IsNullOrWhiteSpace(edge.FromPort) || string.IsNullOrWhiteSpace(edge.ToPort))
            { Add(null, L.F("PresetErrGraphEdge", index), true); continue; }
            if (!byId.TryGetValue(edge.FromNode, out var from) || !byId.TryGetValue(edge.ToNode, out var to))
            {
                Add(byId.ContainsKey(edge.FromNode) ? edge.ToNode : edge.FromNode, L.F("PresetErrGraphEdgeNode", index, byId.ContainsKey(edge.FromNode) ? edge.ToNode : edge.FromNode));
                continue;
            }
            if (from.Id == to.Id) { Add(from.Id, L.T("GraphIssueSelfEdge")); continue; }
            var fromOk = OutputPortsFor(from, models).Any(p => string.Equals(p, edge.FromPort, StringComparison.OrdinalIgnoreCase));
            var toOk = InputPortsFor(to).Any(p => string.Equals(p, edge.ToPort, StringComparison.OrdinalIgnoreCase));
            if (!fromOk) Add(from.Id, L.F("GraphIssueInvalidPort", from.Id, edge.FromPort));
            if (!toOk) Add(to.Id, L.F("GraphIssueInvalidPort", to.Id, edge.ToPort));
            if (!fromOk || !toOk) continue;
            var key = $"{edge.FromNode}|{edge.FromPort}|{edge.ToNode}|{edge.ToPort}";
            if (!seenEdges.Add(key)) { Add(to.Id, L.T("GraphIssueDuplicateEdge")); continue; }
            if (Edges.Any(e => e != edge && e.FromNode == edge.FromNode && string.Equals(e.FromPort, edge.FromPort, StringComparison.OrdinalIgnoreCase) && e.ToNode == edge.ToNode))
            { Add(to.Id, L.T("GraphIssueFanOut")); continue; }
            if (!incoming[to.Id].TryAdd(edge.ToPort, edge))
                Add(to.Id, L.F("PresetErrGraphPortDuplicate", index, to.Id, edge.ToPort));
        }

        foreach (var node in Nodes.Where(n => n.Type != GraphNodeType.Input))
        {
            var required = node.Type == GraphNodeType.Ensemble
                ? Enumerable.Range(1, Math.Max(0, node.Inputs)).Select(i => $"in{i}").ToList()
                : new List<string> { "in" };
            foreach (var port in required)
                if (!incoming[node.Id].ContainsKey(port))
                    Add(node.Id, L.F("GraphIssueMissingPort", port));
        }

        // Döngüdeki düğümler: Kahn sonrası kalanlar.
        var nonInput = Nodes.Where(n => n.Type != GraphNodeType.Input && byId.ContainsKey(n.Id)).ToList();
        var ids = new HashSet<string>(nonInput.Select(n => n.Id), StringComparer.Ordinal);
        var indegree = nonInput.ToDictionary(n => n.Id, _ => 0, StringComparer.Ordinal);
        var outgoing = nonInput.ToDictionary(n => n.Id, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var edge in Edges ?? [])
        {
            if (!ids.Contains(edge.FromNode) || !ids.Contains(edge.ToNode)) continue;
            outgoing[edge.FromNode].Add(edge.ToNode);
            indegree[edge.ToNode]++;
        }
        var queue = new Queue<string>(nonInput.Where(n => indegree[n.Id] == 0).Select(n => n.Id));
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!visited.Add(id)) continue;
            foreach (var next in outgoing[id])
                if (--indegree[next] == 0) queue.Enqueue(next);
        }
        foreach (var node in nonInput.Where(n => !visited.Contains(n.Id)))
            Add(node.Id, L.T("GraphIssueCycle"));

        return issues;
    }

    public static List<double> ParseWeights(string? weights)
    {
        var result = new List<double>();
        if (string.IsNullOrWhiteSpace(weights)) return result;
        foreach (var part in weights.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (double.TryParse(part.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                result.Add(value);
            else
                result.Add(double.NaN);
        }
        return result;
    }

    public static bool TryEnsemblePort(string? port, out int index)
    {
        index = 0;
        if (string.IsNullOrEmpty(port)) return false;
        var match = Regex.Match(port, "^in(\\d+)$");
        return match.Success && int.TryParse(match.Groups[1].Value, out index);
    }

    public static bool IsSafeLabel(string label)
    {
        var trimmed = label.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 80) return false;
        if (trimmed is "." or "..") return false;
        return trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
               trimmed.IndexOfAny(['/', '\\', ':']) < 0 &&
               !trimmed.Any(char.IsControl);
    }

    /// <summary>Lineer Stemline adımlarını eşdeğer MVSep grafiğine çevirir.</summary>
    public static PresetGraph FromSteps(IReadOnlyList<PresetStep> steps, IReadOnlyList<AlgorithmModel>? models = null)
    {
        if (steps.Count == 0) throw new PresetFormatException(L.T("PresetErrNoSteps"));
        var graph = new PresetGraph();
        var input = new PresetGraphNode { Id = "n0", Type = GraphNodeType.Input, Pos = [20, 220] };
        graph.Nodes.Add(input);

        var previous = "n0";
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var node = new PresetGraphNode
            {
                Id = $"n{i + 1}",
                Type = GraphNodeType.Algorithm,
                Pos = [280 + 310 * i, 160],
                RenderId = step.ModelId,
                ModelName = step.ModelName,
                OutputFormat = PresetStep.NormalizeFormat(step.OutputFormat),
            };
            // add_optN anahtarlarını MVSep'in kullandığı sunucu anahtarlarına çevir (ör. model_type).
            foreach (var kv in step.Options)
                node.Options[ModelCatalog.ServerOptionKey(step.ModelId, kv.Key, models)] = kv.Value;
            graph.Nodes.Add(node);
            var fromPort = previous == input.Id ? "out" : "vocals";
            graph.Edges.Add(new PresetGraphEdge { FromNode = previous, FromPort = fromPort, ToNode = node.Id, ToPort = "in" });
            previous = node.Id;
        }

        var outX = 280 + 310 * steps.Count + 40;
        var vocals = new PresetGraphNode { Id = $"n{steps.Count + 1}", Type = GraphNodeType.Output, Pos = [outX, 120], Label = "Vocal" };
        var instrumental = new PresetGraphNode { Id = $"n{steps.Count + 2}", Type = GraphNodeType.Output, Pos = [outX, 420], Label = "Instrumental" };
        graph.Nodes.Add(vocals);
        graph.Nodes.Add(instrumental);
        graph.Edges.Add(new PresetGraphEdge { FromNode = previous, FromPort = "vocals", ToNode = vocals.Id, ToPort = "in" });
        graph.Edges.Add(new PresetGraphEdge { FromNode = "n1", FromPort = "instrum", ToNode = instrumental.Id, ToPort = "in" });
        return graph;
    }
}

/// <summary>MVSep preset grafiği JSON'unu okur ve yazar.</summary>
public static class PresetGraphIO
{
    /// <summary>MVSep grafiğini (kök nesne içindeki "graph") okur.</summary>
    public static Preset Parse(JsonElement root, IReadOnlyList<AlgorithmModel>? models = null)
    {
        if (!root.TryGetProperty("graph", out var graphEl) || graphEl.ValueKind != JsonValueKind.Object)
            throw new PresetFormatException(L.T("PresetErrInvalid"));

        var version = GetInt(graphEl, "version") ?? PresetGraph.SupportedVersion;
        if (version != PresetGraph.SupportedVersion)
            throw new PresetFormatException(L.F("PresetErrGraphVersion", version));

        if (!graphEl.TryGetProperty("nodes", out var nodesEl) || nodesEl.ValueKind != JsonValueKind.Object)
            throw new PresetFormatException(L.T("PresetErrInvalid"));

        var graph = new PresetGraph { Version = version };
        foreach (var prop in nodesEl.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object)
                throw new PresetFormatException(L.F("PresetErrGraphParams", prop.Name, "?"));
            var nodeEl = prop.Value;
            var type = (GetString(nodeEl, "type") ?? "").Trim().ToLowerInvariant();
            if (!GraphNodeType.IsKnown(type))
                throw new PresetFormatException(L.F("PresetErrGraphNodeType", prop.Name, GetString(nodeEl, "type") ?? ""));

            var node = new PresetGraphNode
            {
                Id = prop.Name,
                Type = type,
                Pos = GetPos(nodeEl),
            };
            if (nodeEl.TryGetProperty("params", out var paramsEl) && paramsEl.ValueKind == JsonValueKind.Object)
                ParseParams(node, paramsEl, models);
            else if (type != GraphNodeType.Input)
                throw new PresetFormatException(L.F("PresetErrGraphParams", prop.Name, type));

            if (type == GraphNodeType.Algorithm && models != null && string.IsNullOrEmpty(node.ModelName))
                node.ModelName = models.FirstOrDefault(m => m.RenderId == node.RenderId)?.Name ?? "";
            graph.Nodes.Add(node);
        }

        if (graphEl.TryGetProperty("edges", out var edgesEl))
        {
            if (edgesEl.ValueKind != JsonValueKind.Array)
                throw new PresetFormatException(L.T("PresetErrGraphEdgeFormat"));
            var index = 0;
            foreach (var edgeEl in edgesEl.EnumerateArray())
            {
                index++;
                if (edgeEl.ValueKind != JsonValueKind.Object ||
                    !edgeEl.TryGetProperty("from", out var fromEl) || fromEl.ValueKind != JsonValueKind.Array || fromEl.GetArrayLength() < 2 ||
                    !edgeEl.TryGetProperty("to", out var toEl) || toEl.ValueKind != JsonValueKind.Array || toEl.GetArrayLength() < 2 ||
                    fromEl[0].ValueKind != JsonValueKind.String || fromEl[1].ValueKind != JsonValueKind.String ||
                    toEl[0].ValueKind != JsonValueKind.String || toEl[1].ValueKind != JsonValueKind.String)
                    throw new PresetFormatException(L.F("PresetErrGraphEdge", index));
                graph.Edges.Add(new PresetGraphEdge
                {
                    FromNode = fromEl[0].GetString() ?? "",
                    FromPort = fromEl[1].GetString() ?? "",
                    ToNode = toEl[0].GetString() ?? "",
                    ToPort = toEl[1].GetString() ?? "",
                });
            }
        }

        // Görsel konum eksikse otomatik yerleştir.
        graph.AssignMissingPositions();
        graph.Validate();

        var name = (GetString(root, "name") ?? "").Trim();
        if (name.Length == 0) name = L.T("PresetImportedName");
        return new Preset
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Graph = graph,
            MvsepPresetId = GetInt(root, "preset_id") ?? GetInt(root, "mvsep_preset_id") ?? GetInt(root, "mvsepPresetId"),
        };
    }

    private static void ParseParams(PresetGraphNode node, JsonElement p, IReadOnlyList<AlgorithmModel>? models)
    {
        switch (node.Type)
        {
            case GraphNodeType.Input:
                break;

            case GraphNodeType.Algorithm:
                node.RenderId = GetInt(p, "render_id") ?? GetInt(p, "sep_type") ?? GetInt(p, "model_id") ?? 0;
                if (node.RenderId <= 0)
                    throw new PresetFormatException(L.F("PresetErrGraphAlgModel", node.Id));
                node.OutputFormat = PresetStep.NormalizeFormat(GetInt(p, "output_format") ?? Chain.OutputFormatWav16);
                node.ModelName = (GetString(p, "model_name") ?? "").Trim();
                node.Options = ParseOptions(p);
                if (models != null && string.IsNullOrEmpty(node.ModelName))
                    node.ModelName = models.FirstOrDefault(m => m.RenderId == node.RenderId)?.Name ?? "";
                break;

            case GraphNodeType.Ensemble:
                node.Inputs = GetInt(p, "inputs") ?? 0;
                node.Weights = ParseWeightsValue(p, "weights");
                node.Mode = (GetString(p, "mode") ?? "").Trim();
                break;

            case GraphNodeType.Output:
                node.Label = (GetString(p, "label") ?? "").Trim();
                node.OutputFormat = PresetStep.NormalizeFormat(GetInt(p, "output_format") ?? Chain.OutputFormatWav16);
                break;
        }
    }

    private static Dictionary<string, string> ParseOptions(JsonElement p)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!p.TryGetProperty("options", out var opt) || opt.ValueKind == JsonValueKind.Null) return options;
        if (opt.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in opt.EnumerateObject())
                options[prop.Name] = ValueText(prop.Value);
        }
        else if (opt.ValueKind == JsonValueKind.Array)
        {
            // MVSep boş seçenekleri [] olarak yazar; dolu dizide nesne öğeleri de kabul edilir.
            foreach (var item in opt.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                foreach (var prop in item.EnumerateObject())
                {
                    if (prop.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                        options[prop.Name] = ValueText(prop.Value);
                }
            }
        }
        else
        {
            throw new PresetFormatException(L.F("PresetErrGraphParams", "options", "options"));
        }
        return options;
    }

    private static string ParseWeightsValue(JsonElement p, string name)
    {
        if (!p.TryGetProperty(name, out var w) || w.ValueKind == JsonValueKind.Null) return "";
        if (w.ValueKind == JsonValueKind.String) return (w.GetString() ?? "").Trim();
        if (w.ValueKind == JsonValueKind.Array)
            return string.Join(" ", w.EnumerateArray().Select(x => x.ValueKind switch
            {
                JsonValueKind.Number => x.GetRawText(),
                JsonValueKind.String => x.GetString() ?? "",
                _ => "",
            }).Where(s => s.Length > 0));
        if (w.ValueKind == JsonValueKind.Number) return w.GetRawText();
        return "";
    }

    private static List<double>? GetPos(JsonElement nodeEl)
    {
        if (!nodeEl.TryGetProperty("pos", out var pos) || pos.ValueKind != JsonValueKind.Array) return null;
        var result = new List<double>();
        foreach (var item in pos.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out var d)) result.Add(d);
            else return null;
        }
        return result;
    }

    private static string ValueText(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.Number => el.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => el.GetRawText(),
    };

    /// <summary>Grafı MVSep preset grafiği JSON metnine çevirir.</summary>
    public static string Write(string name, PresetGraph graph)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("name", name);
            writer.WritePropertyName("graph");
            writer.WriteStartObject();
            writer.WriteNumber("version", PresetGraph.SupportedVersion);

            writer.WritePropertyName("nodes");
            writer.WriteStartObject();
            foreach (var node in graph.Nodes)
            {
                writer.WritePropertyName(node.Id);
                writer.WriteStartObject();
                writer.WriteString("type", node.Type);
                if (node.Pos is { Count: > 0 })
                {
                    writer.WritePropertyName("pos");
                    writer.WriteStartArray();
                    foreach (var p in node.Pos) writer.WriteNumberValue(p);
                    writer.WriteEndArray();
                }
                writer.WritePropertyName("params");
                writer.WriteStartObject();
                switch (node.Type)
                {
                    case GraphNodeType.Algorithm:
                        writer.WriteNumber("render_id", node.RenderId);
                        if (PresetStep.NormalizeFormat(node.OutputFormat) == 2)
                            writer.WriteNumber("output_format", 2);
                        writer.WritePropertyName("options");
                        if (node.Options.Count == 0)
                        {
                            writer.WriteStartArray();
                            writer.WriteEndArray();
                        }
                        else
                        {
                            writer.WriteStartObject();
                            foreach (var kv in node.Options) writer.WriteString(kv.Key, kv.Value);
                            writer.WriteEndObject();
                        }
                        break;
                    case GraphNodeType.Ensemble:
                        writer.WriteNumber("inputs", node.Inputs);
                        writer.WriteString("weights", node.Weights);
                        writer.WriteString("mode", string.IsNullOrWhiteSpace(node.Mode) ? PresetGraph.EnsembleModeAverage : node.Mode);
                        break;
                    case GraphNodeType.Output:
                        writer.WriteString("label", node.Label);
                        if (PresetStep.NormalizeFormat(node.OutputFormat) == 2)
                            writer.WriteNumber("output_format", 2);
                        break;
                }
                writer.WriteEndObject();
                writer.WriteEndObject();
            }
            writer.WriteEndObject();

            writer.WritePropertyName("edges");
            writer.WriteStartArray();
            foreach (var edge in graph.Edges)
            {
                writer.WriteStartObject();
                writer.WritePropertyName("from");
                writer.WriteStartArray();
                writer.WriteStringValue(edge.FromNode);
                writer.WriteStringValue(edge.FromPort);
                writer.WriteEndArray();
                writer.WritePropertyName("to");
                writer.WriteStartArray();
                writer.WriteStringValue(edge.ToNode);
                writer.WriteStringValue(edge.ToPort);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? GetInt(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }
}
