using System.Globalization;

namespace Stemline.Core;

/// <summary>
/// MVSep preset grafiği yürütücüsü: algorithm düğümleri MVSep işi oluşturur, ensemble düğümleri
/// girdileri ağırlıklı ortalar, output düğümleri label'ıyla şarkı klasörüne yazar.
/// </summary>
public sealed partial class PipelineRunner
{
    private async Task<PipelineResult> RunGraphAsync(
        string fullInput,
        FileInfo inputInfo,
        Preset preset,
        AppSettings config,
        string workDir,
        string outputRoot,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var graph = preset.Graph!;
        try
        {
            graph.Validate();
        }
        catch (PresetFormatException ex)
        {
            throw new MvsepApiException(ApiErrorKind.InvalidRequest, ex.Message, "invalid preset graph", isTransient: false, ex);
        }

        var checkpoint = LoadOrCreateCheckpoint(fullInput, inputInfo, preset, workDir, outputRoot, onLog);
        var songFolder = checkpoint.SongFolder;
        var tempsDir = Path.Combine(songFolder, TempFolderName);
        var order = graph.ExecutionOrder();
        var total = Math.Max(1, order.Count);
        var callOptions = new ApiCallOptions(config.TimeoutSeconds);
        checkpoint.GraphOutputs ??= [];
        // Artık var olmayan önceki çıkışları temizle.
        foreach (var key in checkpoint.GraphOutputs.Where(kv => !File.Exists(kv.Value)).Select(kv => kv.Key).ToList())
            checkpoint.GraphOutputs.Remove(key);

        try
        {
            Directory.CreateDirectory(tempsDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ApiErrors.File(L.F("RunnerWorkFolder", ex.Message), ex.ToString(), ex);
        }

        var outputs = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var kv in checkpoint.GraphOutputs)
        {
            var sep = kv.Key.IndexOf(':');
            if (sep <= 0) continue;
            var nodeId = kv.Key[..sep];
            var port = kv.Key[(sep + 1)..];
            if (!outputs.TryGetValue(nodeId, out var ports))
                outputs[nodeId] = ports = new Dictionary<string, string>(StringComparer.Ordinal);
            ports[port] = kv.Value;
        }
        foreach (var inputNode in graph.Nodes.Where(n => n.Type == GraphNodeType.Input))
            outputs[inputNode.Id] = new Dictionary<string, string>(StringComparer.Ordinal) { ["out"] = fullInput };

        var algorithmOrdinal = 0;
        var ensembleOrdinal = 0;
        for (var stageIndex = 0; stageIndex < order.Count; stageIndex++)
        {
            ct.ThrowIfCancellationRequested();
            var node = order[stageIndex];
            switch (node.Type)
            {
                case GraphNodeType.Algorithm:
                    algorithmOrdinal++;
                    await RunGraphAlgorithmNodeAsync(
                        graph, node, stageIndex, algorithmOrdinal, total, outputs, checkpoint, workDir, tempsDir,
                        config, callOptions, preset, onProgress, onLog, ct).ConfigureAwait(false);
                    break;
                case GraphNodeType.Ensemble:
                    ensembleOrdinal++;
                    RunGraphEnsembleNode(graph, node, stageIndex, ensembleOrdinal, total, outputs, checkpoint, workDir, tempsDir, onProgress, onLog);
                    break;
                case GraphNodeType.Output:
                    RunGraphOutputNode(graph, node, stageIndex, total, outputs, checkpoint, workDir, songFolder, onProgress, onLog);
                    break;
            }
        }

        // Output düğümlerinin dosyalarını topla; Vocal/Instrumental etiketleri öncelikli.
        var finalOutputs = new List<(string Label, string Path)>();
        foreach (var outputNode in graph.OutputNodes)
        {
            var stage = checkpoint.StageFor(outputNode.Id);
            if (string.IsNullOrEmpty(stage.OutputFile) || !File.Exists(stage.OutputFile))
                throw new PipelineStageException(outputNode.Id, outputNode.Label, L.F("RunnerGraphOutputMissing", outputNode.Label), canResume: true);
            finalOutputs.Add((outputNode.Label.Trim(), stage.OutputFile));
        }

        string? vocalPath = null;
        string? instrumentalPath = null;
        foreach (var (label, path) in finalOutputs)
        {
            var key = label.ToLowerInvariant();
            if (vocalPath == null && key is "vocal" or "vocals")
                vocalPath = path;
            else if (instrumentalPath == null && key is "instrumental" or "instrum")
                instrumentalPath = path;
        }
        vocalPath ??= finalOutputs[0].Path;
        instrumentalPath ??= finalOutputs.FirstOrDefault(f => !string.Equals(f.Path, vocalPath, StringComparison.OrdinalIgnoreCase)).Path;

        if (config.CleanTempsAfterRun)
        {
            TryDeleteDirectory(tempsDir);
            onLog(L.F("RunnerTempsCleaned", tempsDir));
        }

        onLog(L.F("RunnerSongFolder", songFolder));
        onProgress(new PipelineProgress(order.Count - 1, StageRunState.Done, L.T("RunnerOutputsSaved"), 1, 1));
        return PipelineResult.Completed(vocalPath, instrumentalPath, songFolder);
    }

    private static string GraphNodeTitle(PresetGraphNode node) => node.Type switch
    {
        GraphNodeType.Algorithm => string.IsNullOrWhiteSpace(node.ModelName) ? $"Model {node.RenderId}" : node.ModelName,
        GraphNodeType.Ensemble => $"Ensemble {node.Id}",
        GraphNodeType.Output => node.Label,
        _ => node.Id,
    };

    private string ResolveGraphInput(PresetGraph graph, PresetGraphNode node, string port, Dictionary<string, Dictionary<string, string>> outputs)
    {
        var edge = graph.Edges.FirstOrDefault(e => e.ToNode == node.Id && e.ToPort == port);
        if (edge == null)
            throw new PresetFormatException(L.F("PresetErrGraphPortMissing", node.Id, node.Id, port));
        if (outputs.TryGetValue(edge.FromNode, out var fromPorts) &&
            fromPorts.TryGetValue(edge.FromPort, out var path) && File.Exists(path))
            return path;
        throw new PresetFormatException(L.F("RunnerPrevOutputMissing", GraphNodeTitle(node), $"{edge.FromNode}.{edge.FromPort}"));
    }

    private async Task RunGraphAlgorithmNodeAsync(
        PresetGraph graph,
        PresetGraphNode node,
        int stageIndex,
        int algorithmOrdinal,
        int total,
        Dictionary<string, Dictionary<string, string>> outputs,
        SongCheckpoint checkpoint,
        string workDir,
        string tempsDir,
        AppSettings config,
        ApiCallOptions callOptions,
        Preset preset,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var title = GraphNodeTitle(node);
        var stage = checkpoint.StageFor(node.Id);
        var usedPorts = graph.Edges.Where(e => e.FromNode == node.Id).Select(e => e.FromPort)
            .Distinct(StringComparer.Ordinal).ToList();
        if (usedPorts.Count == 0) usedPorts.Add("vocals");
        var primaryPort = usedPorts.Contains("vocals", StringComparer.OrdinalIgnoreCase) ? "vocals" : usedPorts[0];

        // Kayıtlı çıkışların tümü yerindeyse adımı yeniden çalıştırma.
        if (stage.State == StageRunState.Done &&
            usedPorts.All(p => outputs.TryGetValue(node.Id, out var ports) && ports.TryGetValue(p, out var path) && IsValidAudio(path, node.OutputFormat)))
        {
            onLog(L.F("RunnerStepAlreadyDone", title));
            onProgress(new PipelineProgress(stageIndex, StageRunState.Done, L.T("RunnerStepDone"), 1, Overall(stageIndex, 1, total)));
            return;
        }
        if (stage.State == StageRunState.Done)
        {
            onLog(L.F("RunnerSavedOutputMissing", title));
            stage.State = StageRunState.Pending;
            stage.OutputFile = null;
            ClearGraphOutputs(checkpoint, node.Id);
            SaveCheckpoint(workDir, checkpoint);
        }
        if (stage.State == StageRunState.Failed)
        {
            stage.Hash = null;
            stage.State = StageRunState.Pending;
        }

        string inputPath;
        try
        {
            inputPath = ResolveGraphInput(graph, node, "in", outputs);
        }
        catch (PresetFormatException ex)
        {
            var msg = L.F("RunnerStoppedStage", title, ex.Message);
            onLog("✗ " + msg);
            throw new PipelineStageException(node.Id, title, msg, canResume: false, ex);
        }

        var apiOptions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in node.Options)
            apiOptions[ModelCatalog.ApiOptionKey(node.RenderId, kv.Key, _models)] = kv.Value;
        var format = PresetStep.NormalizeFormat(node.OutputFormat);
        var ext = format == 2 ? ".flac" : ".wav";
        var chainStep = new ChainStep($"node:{node.Id}", title, node.RenderId, apiOptions, title, "", format);

        try
        {
            SeparationStatus? status = null;

            if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
            {
                var resumedHash = stage.Hash;
                onLog(L.F("RunnerResumeFound", title, ShortHash(resumedHash)));
                onProgress(new PipelineProgress(stageIndex, StageRunState.Running, L.T("RunnerResumeChecking"), 0.02, Overall(stageIndex, 0.02, total)));
                try
                {
                    status = await _api.GetStatusAsync(config.Server, resumedHash, callOptions, ct).ConfigureAwait(false);
                }
                catch (MvsepApiException ex) when (ex.Kind == ApiErrorKind.NotFound)
                {
                    onLog(L.T("RunnerResumeJobGone"));
                    stage.Hash = null;
                    stage.State = StageRunState.Pending;
                    status = null;
                }

                if (status != null && status.IsActive)
                {
                    ReportServerStatus(status, stageIndex, chainStep, total, onProgress);
                    status = await _api.WaitForCompletionAsync(config.Server, resumedHash, callOptions,
                        s => ReportServerStatus(s, stageIndex, chainStep, total, onProgress), onLog, ct).ConfigureAwait(false);
                }

                if (status != null && status.IsFailed)
                {
                    onLog(L.F("RunnerPrevJobFailed", FailureText(status)));
                    stage.Hash = null;
                    stage.State = StageRunState.Pending;
                    stage.LastError = FailureText(status);
                    SaveCheckpoint(workDir, checkpoint);
                    status = null;
                }
                else if (status != null && !status.IsDone)
                {
                    throw ApiErrors.Protocol(L.F("RunnerUnexpectedStatus", status.Status));
                }
            }

            if (status == null)
            {
                onProgress(new PipelineProgress(stageIndex, StageRunState.Running, L.T("RunnerCreatingJob"), 0.03, Overall(stageIndex, 0.03, total)));
                var newHash = await _api.CreateSeparationAsync(
                    config.Server,
                    config.ApiKey,
                    new SeparationRequest(inputPath, chainStep),
                    callOptions,
                    onLog,
                    ct).ConfigureAwait(false);
                stage.Hash = newHash;
                stage.State = StageRunState.Running;
                stage.OutputFile = null;
                stage.LastError = null;
                stage.UpdatedAtUtc = DateTime.UtcNow;
                ClearGraphOutputs(checkpoint, node.Id);
                SaveCheckpoint(workDir, checkpoint);
                onLog(L.F("RunnerJobCreated", title, ShortHash(newHash)));
                onProgress(new PipelineProgress(stageIndex, StageRunState.Running, L.T("RunnerQueued"), 0.06, Overall(stageIndex, 0.06, total)));
                status = await _api.WaitForCompletionAsync(config.Server, newHash, callOptions,
                    s => ReportServerStatus(s, stageIndex, chainStep, total, onProgress), onLog, ct).ConfigureAwait(false);
            }

            if (status.IsFailed)
            {
                var reason = FailureText(status);
                stage.State = StageRunState.Failed;
                stage.LastError = reason;
                stage.UpdatedAtUtc = DateTime.UtcNow;
                SaveCheckpoint(workDir, checkpoint);
                var msg = L.F("RunnerJobFailed", title, reason);
                onLog("✗ " + msg);
                throw new PipelineStageException(node.Id, title, msg, canResume: false);
            }
            if (!status.IsDone)
                throw ApiErrors.Protocol(L.F("RunnerUnexpectedStatus", status.Status));

            // Her kullanılan port için doğru dosyayı indir.
            if (!outputs.TryGetValue(node.Id, out var nodePorts))
                outputs[node.Id] = nodePorts = new Dictionary<string, string>(StringComparer.Ordinal);
            string? primaryPath = null;
            foreach (var port in usedPorts)
            {
                ct.ThrowIfCancellationRequested();
                var file = SelectGraphPortFile(status.Files, node, port);
                var isPrimary = ReferenceEquals(port, primaryPort) || port == primaryPort;
                var target = isPrimary
                    ? TempStepPath(tempsDir, algorithmOrdinal - 1, title, ext)
                    : Path.Combine(tempsDir, $"{algorithmOrdinal:00} - {SanitizeFileName(title, 60)} ({PortSuffix(port)}){ext}");
                var part = target + ".part";
                await DownloadCheckedAsync(file, part, ext, config, callOptions, stageIndex, title, total, onProgress, onLog, ct).ConfigureAwait(false);
                try
                {
                    File.Move(part, target, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    TryDelete(part);
                    throw ApiErrors.File(L.F("RunnerDownloadsNotSaved", ex.Message), ex.ToString(), ex);
                }
                nodePorts[port] = target;
                checkpoint.GraphOutputs[$"{node.Id}:{port}"] = target;
                if (port == primaryPort) primaryPath = target;
                onLog(L.F("RunnerIntermediateOutput", target));
            }

            stage.OutputFile = primaryPath;
            stage.State = StageRunState.Done;
            stage.LastError = null;
            stage.UpdatedAtUtc = DateTime.UtcNow;
            SaveCheckpoint(workDir, checkpoint);
            onProgress(new PipelineProgress(stageIndex, StageRunState.Done, L.T("RunnerCompleted"), 1, Overall(stageIndex, 1, total)));
            onLog(L.F("RunnerStepCompleted", title));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
            {
                onProgress(new PipelineProgress(stageIndex, StageRunState.Running, L.T("RunnerCancelling"), 0.02, Overall(stageIndex, 0.02, total)));
                onLog(L.T("RunnerCancelRequested"));
                var canceledOnServer = false;
                try
                {
                    canceledOnServer = await _api.CancelJobAsync(config.Server, config.ApiKey, stage.Hash, callOptions, onLog, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    onLog(L.F("RunnerCancelServerError", ex.Message));
                }
                stage.State = StageRunState.Running;
                stage.UpdatedAtUtc = DateTime.UtcNow;
                SaveCheckpoint(workDir, checkpoint);
                onLog(canceledOnServer ? L.T("RunnerCancelServerOk") : L.T("RunnerCancelServerFailed"));
            }
            else if (stage.State != StageRunState.Done)
            {
                stage.State = StageRunState.Failed;
                stage.LastError = L.T("RunnerUserCancelled");
                stage.UpdatedAtUtc = DateTime.UtcNow;
                SaveCheckpoint(workDir, checkpoint);
            }
            onLog(L.T("RunnerCancelled"));
            throw;
        }
        catch (PipelineStageException)
        {
            throw;
        }
        catch (MvsepApiException ex)
        {
            var keepHash = stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash) && KeepHashOnError(ex);
            if (stage.State != StageRunState.Done)
            {
                if (ex.Kind == ApiErrorKind.NotFound) stage.Hash = null;
                stage.State = keepHash ? StageRunState.Running : StageRunState.Failed;
                stage.LastError = ex.UserMessage;
                stage.UpdatedAtUtc = DateTime.UtcNow;
                SaveCheckpoint(workDir, checkpoint);
            }
            var canResume = stage.State == StageRunState.Running || checkpoint.Stages.Any(s => s.State == StageRunState.Done);
            var msg = L.F("RunnerStoppedStage", title, ex.UserMessage);
            onLog("✗ " + msg);
            if (canResume) onLog(L.T("RunnerStepsKept"));
            throw new PipelineStageException(node.Id, title, msg, canResume, ex);
        }
        catch (Exception ex)
        {
            if (stage.State != StageRunState.Done)
            {
                stage.State = StageRunState.Failed;
                stage.LastError = ex.Message;
                stage.UpdatedAtUtc = DateTime.UtcNow;
                SaveCheckpoint(workDir, checkpoint);
            }
            var msg = L.F("RunnerStepUnexpected", title, ex.Message);
            onLog("✗ " + msg);
            throw new PipelineStageException(node.Id, title, msg, canResume: stage.State == StageRunState.Done, ex);
        }
    }

    private static void ClearGraphOutputs(SongCheckpoint checkpoint, string nodeId)
    {
        var prefix = nodeId + ":";
        foreach (var key in checkpoint.GraphOutputs.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            checkpoint.GraphOutputs.Remove(key);
    }

    private static string PortSuffix(string port)
    {
        var key = port.Trim().ToLowerInvariant();
        if (key is "instrum" or "instrumental" or "instrumentals") return "instrumental";
        return key.Length == 0 ? "out" : SanitizeFileName(key, 30);
    }

    /// <summary>Graf portunu MVSep'in döndürdüğü dosyalardan seçer.</summary>
    private SeparationFile SelectGraphPortFile(IReadOnlyList<SeparationFile> files, PresetGraphNode node, string port)
    {
        if (files.Count == 0)
            throw ApiErrors.Protocol(L.T("StemNoFiles"), transient: true);
        var key = port.Trim().ToLowerInvariant();

        // 1) Canlı model kataloğundaki port → dosya türü eşlemesi (ör. other → Other, vocals → Dry vocals).
        var model = ModelCatalog.FindModel(node.RenderId, _models);
        if (model != null)
        {
            var mapped = model.OutputPorts.FirstOrDefault(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
            if (!string.IsNullOrEmpty(mapped))
            {
                var match = files.FirstOrDefault(f => NormalizeStem(f.Type) == NormalizeStem(mapped));
                if (match != null) return match;
            }
        }

        // 2) Bilinen port adları.
        if (key is "vocals" or "vocal" or "dry")
        {
            try { return StemSelector.SelectVocals(files, node.RenderId); }
            catch (MvsepApiException) { }
        }
        if (key is "instrum" or "instrumental" or "instrumentals")
        {
            try { return StemSelector.SelectInstrumental(files); }
            catch (MvsepApiException) { }
            var other = files.FirstOrDefault(f => NormalizeStem(f.Type).Contains("other", StringComparison.Ordinal));
            if (other != null) return other;
        }
        if (key == "other")
        {
            var exact = files.FirstOrDefault(f => NormalizeStem(f.Type) == "other");
            if (exact != null) return exact;
            var partial = files.FirstOrDefault(f => NormalizeStem(f.Type).Contains("other", StringComparison.Ordinal));
            if (partial != null) return partial;
        }

        // 3) Port adıyla birebir/İçeren dosya türü veya indirme dosya adı.
        var normalized = NormalizeStem(key);
        var byType = files.FirstOrDefault(f => NormalizeStem(f.Type) == normalized)
            ?? files.FirstOrDefault(f => NormalizeStem(f.Type).Contains(normalized, StringComparison.Ordinal));
        if (byType != null) return byType;
        var byName = files.FirstOrDefault(f =>
            Path.GetFileNameWithoutExtension(f.Download).ToLowerInvariant().Contains(key, StringComparison.Ordinal));
        if (byName != null) return byName;

        if (files.Count == 1) return files[0];

        var labels = string.Join(", ", files.Select(f => f.DisplayLabel));
        throw new MvsepApiException(
            ApiErrorKind.Protocol,
            L.F("RunnerGraphPortMissing", node.Id, port, labels),
            $"no stem for port {port} on node {node.Id}",
            isTransient: false);
    }

    private static string NormalizeStem(string? value) =>
        (value ?? "").Trim().ToLowerInvariant().Replace('_', ' ').Replace('-', ' ');

    private void RunGraphEnsembleNode(
        PresetGraph graph,
        PresetGraphNode node,
        int stageIndex,
        int ensembleOrdinal,
        int total,
        Dictionary<string, Dictionary<string, string>> outputs,
        SongCheckpoint checkpoint,
        string workDir,
        string tempsDir,
        Action<PipelineProgress> onProgress,
        Action<string> onLog)
    {
        var title = GraphNodeTitle(node);
        var stage = checkpoint.StageFor(node.Id);
        var existing = outputs.TryGetValue(node.Id, out var known) && known.TryGetValue("out", out var knownPath) ? knownPath : null;
        if (stage.State == StageRunState.Done && existing != null && IsValidAudio(existing, ".wav"))
        {
            onLog(L.F("RunnerStepAlreadyDone", title));
            onProgress(new PipelineProgress(stageIndex, StageRunState.Done, L.T("RunnerStepDone"), 1, Overall(stageIndex, 1, total)));
            return;
        }

        try
        {
            var inputPaths = new List<string>();
            for (var i = 1; i <= node.Inputs; i++)
                inputPaths.Add(ResolveGraphInput(graph, node, $"in{i}", outputs));
            var weights = PresetGraph.ParseWeights(node.Weights);
            if (weights.Count != node.Inputs || weights.Any(double.IsNaN))
                throw new PresetFormatException(L.F("PresetErrGraphEnsembleWeights", node.Id, node.Inputs, weights.Count));

            // Ensemble çıktısı doğrudan bir Output düğümüne gidiyorsa onun etiketiyle adlandır.
            var label = graph.Edges
                .Where(e => e.FromNode == node.Id)
                .Select(e => graph.Node(e.ToNode))
                .FirstOrDefault(n => n?.Type == GraphNodeType.Output)?.Label;
            var name = string.IsNullOrWhiteSpace(label) ? node.Id : SanitizeFileName(label!.Trim(), 40);
            var target = Path.Combine(tempsDir, $"{ensembleOrdinal:00} - ensemble - {name}.wav");

            onLog(L.F("RunnerEnsembleMixing", title, inputPaths.Count));
            WavMixer.Mix(inputPaths, weights, target);

            if (!outputs.TryGetValue(node.Id, out var nodePorts))
                outputs[node.Id] = nodePorts = new Dictionary<string, string>(StringComparer.Ordinal);
            nodePorts["out"] = target;
            checkpoint.GraphOutputs[$"{node.Id}:out"] = target;
            stage.OutputFile = target;
            stage.State = StageRunState.Done;
            stage.LastError = null;
            stage.UpdatedAtUtc = DateTime.UtcNow;
            SaveCheckpoint(workDir, checkpoint);
            onLog(L.F("RunnerEnsembleMixed", title, target));
            onProgress(new PipelineProgress(stageIndex, StageRunState.Done, L.T("RunnerCompleted"), 1, Overall(stageIndex, 1, total)));
        }
        catch (PresetFormatException ex)
        {
            stage.State = StageRunState.Failed;
            stage.LastError = ex.Message;
            SaveCheckpoint(workDir, checkpoint);
            var msg = L.F("RunnerStoppedStage", title, ex.Message);
            onLog("✗ " + msg);
            throw new PipelineStageException(node.Id, title, msg, canResume: true, ex);
        }
    }

    private void RunGraphOutputNode(
        PresetGraph graph,
        PresetGraphNode node,
        int stageIndex,
        int total,
        Dictionary<string, Dictionary<string, string>> outputs,
        SongCheckpoint checkpoint,
        string workDir,
        string songFolder,
        Action<PipelineProgress> onProgress,
        Action<string> onLog)
    {
        var label = node.Label.Trim();
        var title = label;
        var stage = checkpoint.StageFor(node.Id);
        try
        {
            var source = ResolveGraphInput(graph, node, "in", outputs);
            var ext = Path.GetExtension(source);
            if (string.IsNullOrEmpty(ext)) ext = ".wav";
            var target = Path.Combine(songFolder, label + ext);
            if (stage.State == StageRunState.Done && stage.OutputFile == target && File.Exists(target))
            {
                onLog(L.F("RunnerStepAlreadyDone", title));
                onProgress(new PipelineProgress(stageIndex, StageRunState.Done, L.T("RunnerStepDone"), 1, Overall(stageIndex, 1, total)));
                return;
            }
            CopyAtomic(source, target);
            stage.OutputFile = target;
            stage.State = StageRunState.Done;
            stage.LastError = null;
            stage.UpdatedAtUtc = DateTime.UtcNow;
            SaveCheckpoint(workDir, checkpoint);
            onLog(L.F("RunnerGraphOutputSaved", label, target));
            onProgress(new PipelineProgress(stageIndex, StageRunState.Done, L.T("RunnerCompleted"), 1, Overall(stageIndex, 1, total)));
        }
        catch (PresetFormatException ex)
        {
            var msg = L.F("RunnerStoppedStage", title, ex.Message);
            onLog("✗ " + msg);
            throw new PipelineStageException(node.Id, title, msg, canResume: false, ex);
        }
        catch (MvsepApiException ex)
        {
            var msg = L.F("RunnerStoppedStage", title, ex.UserMessage);
            onLog("✗ " + msg);
            throw new PipelineStageException(node.Id, title, msg, canResume: true, ex);
        }
    }
}
