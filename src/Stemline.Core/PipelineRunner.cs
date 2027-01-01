using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stemline.Core;

/// <summary>
/// Üç adımlı zinciri yürütür: Demucs4 HT → DeEffect → DeNoise (Clean Vocals).
/// Her adımın iş kimliği ve çıktısı diske kaydedilir; hata veya iptal sonrası
/// aynı kaynak dosyayla tekrar başlatıldığında tamamlanan adımlar atlanır,
/// yarım kalan iş kayıtlı hash üzerinden sürdürülür.
/// </summary>
public sealed class PipelineRunner
{
    private static readonly JsonSerializerOptions CheckpointJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly IMvsepApi _api;
    private readonly string _workRoot;

    public string WorkRoot => _workRoot;

    public PipelineRunner(IMvsepApi api, string? workRoot = null)
    {
        _api = api;
        _workRoot = workRoot ?? AppPaths.WorkRoot;
    }

    public string GetWorkDirectory(string inputPath)
    {
        var full = Path.GetFullPath(inputPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full.ToLowerInvariant()))).ToLowerInvariant()[..12];
        var name = SanitizeFileName(Path.GetFileNameWithoutExtension(full), 40);
        return Path.Combine(_workRoot, $"{hash}_{name}");
    }

    /// <summary>Diskte bu şarkıya ait yarım kalmış iş varsa kısa bir açıklama döndürür.</summary>
    public string? DescribeSavedProgress(string inputPath)
    {
        try
        {
            if (!File.Exists(inputPath)) return null;
            var info = new FileInfo(inputPath);
            var path = Path.Combine(GetWorkDirectory(inputPath), "checkpoint.json");
            if (!File.Exists(path)) return null;
            var cp = JsonSerializer.Deserialize<SongCheckpoint>(File.ReadAllText(path, Encoding.UTF8), CheckpointJson);
            if (cp == null || !cp.MatchesSource(info)) return null;
            cp.EnsureStages();
            var done = cp.Stages.Count(s => s.State == StageRunState.Done);
            var active = cp.Stages.Any(s => s.State == StageRunState.Running && !string.IsNullOrEmpty(s.Hash));
            if (done == 0 && !active) return null;
            return active
                ? L.F("RunnerSavedProgressResumable", done)
                : L.F("RunnerSavedProgress", done);
        }
        catch
        {
            return null;
        }
    }

    public async Task<PipelineResult> RunAsync(
        string inputPath,
        AppSettings settings,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var config = settings.Clone();
        config.Normalize();

        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new MvsepApiException(
                ApiErrorKind.Unauthorized,
                L.T("RunnerNoKey"),
                "api key empty", isTransient: false);
        }

        string fullInput;
        FileInfo inputInfo;
        try
        {
            if (string.IsNullOrWhiteSpace(inputPath) || !File.Exists(inputPath))
                throw ApiErrors.File(L.F("RunnerMissingInput", inputPath), inputPath ?? "");
            fullInput = Path.GetFullPath(inputPath);
            inputInfo = new FileInfo(fullInput);
            if (!Chain.IsSupportedAudio(fullInput))
                throw ApiErrors.File(L.F("RunnerUnsupported", Path.GetExtension(fullInput), string.Join(", ", Chain.SupportedExtensions)), fullInput);
            if (inputInfo.Length <= 0)
                throw ApiErrors.File(L.T("RunnerEmptyFile"), fullInput);
        }
        catch (MvsepApiException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw ApiErrors.File(L.F("RunnerInputAccess", ex.Message), ex.ToString(), ex);
        }

        var workDir = GetWorkDirectory(fullInput);
        var outputDir = config.OutputFolder;
        try
        {
            Directory.CreateDirectory(workDir);
            Directory.CreateDirectory(outputDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw ApiErrors.File(L.F("RunnerWorkFolder", ex.Message), ex.ToString(), ex);
        }

        var baseName = Path.GetFileNameWithoutExtension(fullInput);
        var vocalOutputPath = Path.Combine(outputDir, baseName + " - Vocal.wav");
        var instrumentalOutputPath = Path.Combine(outputDir, baseName + " - Instrumental.wav");

        onLog(L.F("RunnerProcessing", Path.GetFileName(fullInput), config.Server.Name, config.TimeoutSeconds));

        var checkpoint = LoadOrCreateCheckpoint(fullInput, inputInfo, workDir, onLog);
        var callOptions = new ApiCallOptions(config.TimeoutSeconds);

        for (var index = 0; index < Chain.Steps.Count; index++)
        {
            ct.ThrowIfCancellationRequested();
            var step = Chain.Steps[index];
            var stage = checkpoint.Stage(step.Id);

            // Önceki adım tamamlanmışsa ve çıktısı yerindeyse yeniden iş oluşturma.
            if (stage.State == StageRunState.Done)
            {
                if (!string.IsNullOrEmpty(stage.OutputFile) && IsValidWav(stage.OutputFile))
                {
                    onLog(L.F("RunnerStepAlreadyDone", step.Title));
                    if (index == 0)
                    {
                        try
                        {
                            await PublishInstrumentalAsync(workDir, instrumentalOutputPath, inputInfo, onLog, ct).ConfigureAwait(false);
                        }
                        catch (MvsepApiException ex)
                        {
                            onLog("✗ " + L.F("RunnerStoppedStage", step.Title, ex.UserMessage));
                            throw new PipelineStageException(step.Id, step.Title, L.F("RunnerStoppedStage", step.Title, ex.UserMessage), canResume: true, ex);
                        }
                    }
                    onProgress(new PipelineProgress(index, StageRunState.Done, L.T("RunnerStepDone"), 1, (index + 1) / (double)Chain.Steps.Count));
                    continue;
                }

                onLog(L.F("RunnerSavedOutputMissing", step.Title));
                stage.State = StageRunState.Pending;
                stage.OutputFile = null;
                SaveCheckpoint(workDir, checkpoint);
            }

            // Başarısız damgalı adımda eski hash'i sürdürmeye çalışma; yeni iş başlat.
            if (stage.State == StageRunState.Failed)
            {
                stage.Hash = null;
                stage.State = StageRunState.Pending;
            }

            string? stageInput;
            if (index == 0)
            {
                stageInput = fullInput;
            }
            else
            {
                var previousStep = Chain.Steps[index - 1];
                stageInput = checkpoint.Stage(previousStep.Id).OutputFile;
                if (string.IsNullOrEmpty(stageInput) || !File.Exists(stageInput))
                {
                    var msg = L.F("RunnerPrevOutputMissing", step.Title, previousStep.Title);
                    onLog("✗ " + msg);
                    throw new PipelineStageException(step.Id, step.Title, msg, canResume: false);
                }
            }

            try
            {
                SeparationStatus? status = null;

                // 1) Yarım kalmış iş varsa önce onu sorgula.
                if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
                {
                    var resumedHash = stage.Hash;
                    onLog(L.F("RunnerResumeFound", step.Title, ShortHash(resumedHash)));
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerResumeChecking"), 0.02, Overall(index, 0.02)));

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
                        ReportServerStatus(status, index, step, onProgress);
                        status = await _api.WaitForCompletionAsync(config.Server, resumedHash, callOptions,
                            s => ReportServerStatus(s, index, step, onProgress), onLog, ct).ConfigureAwait(false);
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

                // 2) Yeni iş oluştur ve tamamlanmasını bekle.
                if (status == null)
                {
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerCreatingJob"), 0.03, Overall(index, 0.03)));
                    var newHash = await _api.CreateSeparationAsync(
                        config.Server,
                        config.ApiKey,
                        new SeparationRequest(stageInput!, step),
                        callOptions,
                        onLog,
                        ct).ConfigureAwait(false);

                    stage.Hash = newHash;
                    stage.State = StageRunState.Running;
                    stage.OutputFile = null;
                    stage.LastError = null;
                    stage.UpdatedAtUtc = DateTime.UtcNow;
                    SaveCheckpoint(workDir, checkpoint);
                    onLog(L.F("RunnerJobCreated", step.Title, ShortHash(newHash)));

                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerQueued"), 0.06, Overall(index, 0.06)));
                    status = await _api.WaitForCompletionAsync(config.Server, newHash, callOptions,
                        s => ReportServerStatus(s, index, step, onProgress), onLog, ct).ConfigureAwait(false);
                }

                if (status.IsFailed)
                {
                    var reason = FailureText(status);
                    stage.State = StageRunState.Failed;
                    stage.LastError = reason;
                    stage.UpdatedAtUtc = DateTime.UtcNow;
                    SaveCheckpoint(workDir, checkpoint);
                    var msg = L.F("RunnerJobFailed", step.Title, reason);
                    onLog("✗ " + msg);
                    throw new PipelineStageException(step.Id, step.Title, msg, canResume: false);
                }

                if (!status.IsDone)
                    throw ApiErrors.Protocol(L.F("RunnerUnexpectedStatus", status.Status));

                // 3) Çıktıları indir, WAV olarak doğrula ve adımı tamamlandı olarak kaydet.
                if (index == 0)
                {
                    await FinalizeDemucsAsync(step, stage, status, workDir, checkpoint, config, callOptions, index, onProgress, onLog, ct).ConfigureAwait(false);
                    await PublishInstrumentalAsync(workDir, instrumentalOutputPath, inputInfo, onLog, ct).ConfigureAwait(false);
                }
                else
                {
                    await FinalizeVocalAsync(step, stage, status, workDir, checkpoint, config, callOptions, index, onProgress, onLog, ct).ConfigureAwait(false);
                }

                onProgress(new PipelineProgress(index, StageRunState.Done, L.T("RunnerCompleted"), 1, (index + 1) / (double)Chain.Steps.Count));
                onLog(L.F("RunnerStepCompleted", step.Title));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
                {
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerCancelling"), 0.02, Overall(index, 0.02)));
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

                    // Hash ve Running durumu korunur: sonraki çalıştırma aynı işi sorgular.
                    stage.State = StageRunState.Running;
                    stage.UpdatedAtUtc = DateTime.UtcNow;
                    SaveCheckpoint(workDir, checkpoint);
                    onLog(canceledOnServer
                        ? L.T("RunnerCancelServerOk")
                        : L.T("RunnerCancelServerFailed"));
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

                var canResume = stage.State == StageRunState.Running || stage.State == StageRunState.Done || checkpoint.Stages.Any(s => s.State == StageRunState.Done);
                var msg = L.F("RunnerStoppedStage", step.Title, ex.UserMessage);
                onLog("✗ " + msg);
                if (canResume) onLog(L.T("RunnerStepsKept"));
                throw new PipelineStageException(step.Id, step.Title, msg, canResume, ex);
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
                var msg = L.F("RunnerStepUnexpected", step.Title, ex.Message);
                onLog("✗ " + msg);
                throw new PipelineStageException(step.Id, step.Title, msg, canResume: stage.State == StageRunState.Done, ex);
            }
        }

        // Son adım tamamlandıktan sonra temiz vokali çıktı klasörüne yaz.
        try
        {
            ct.ThrowIfCancellationRequested();
            var cleanStage = checkpoint.Stage("clean");
            if (string.IsNullOrEmpty(cleanStage.OutputFile) || !IsValidWav(cleanStage.OutputFile))
                throw ApiErrors.File(L.T("RunnerCleanMissing"), cleanStage.OutputFile ?? "");
            CopyAtomic(cleanStage.OutputFile, vocalOutputPath);
            onLog(L.F("RunnerVocalSaved", vocalOutputPath));
            onLog(L.F("RunnerInstrumentalSaved", instrumentalOutputPath));
            onProgress(new PipelineProgress(Chain.Steps.Count - 1, StageRunState.Done, L.T("RunnerOutputsSaved"), 1, 1));
            return PipelineResult.Completed(vocalOutputPath, instrumentalOutputPath);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            onLog(L.T("RunnerCancelled"));
            throw;
        }
        catch (Exception ex) when (ex is not PipelineStageException)
        {
            var message = ex is MvsepApiException apiEx ? apiEx.UserMessage : ex.Message;
            var msg = L.F("RunnerVocalWriteFailed", message);
            onLog("✗ " + msg);
            onLog(L.T("RunnerOutputsKept"));
            throw new PipelineStageException("clean", "Clean Vocals", msg, canResume: true, ex);
        }
    }

    // ---------------------------------------------------------------------
    // Adım çıktılarını indirme / yayınlama
    // ---------------------------------------------------------------------

    private async Task FinalizeDemucsAsync(
        ChainStep step,
        StageCheckpoint stage,
        SeparationStatus status,
        string workDir,
        SongCheckpoint checkpoint,
        AppSettings config,
        ApiCallOptions callOptions,
        int index,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var vocalFile = StemSelector.SelectVocals(status.Files, step.SepType);
        var instrumentalFile = StemSelector.SelectInstrumental(status.Files);
        onLog(L.F("RunnerDownloadsWillBe", vocalFile.DisplayLabel, instrumentalFile.DisplayLabel));

        var finalVocal = Path.Combine(workDir, step.StageFile);
        var finalInstrumental = Path.Combine(workDir, "demucs-instrumental.wav");
        var partVocal = finalVocal + ".part";
        var partInstrumental = finalInstrumental + ".part";

        await DownloadCheckedAsync(vocalFile, partVocal, workDir, config, callOptions, index, step, onProgress, onLog, ct).ConfigureAwait(false);
        await DownloadCheckedAsync(instrumentalFile, partInstrumental, workDir, config, callOptions, index, step, onProgress, onLog, ct).ConfigureAwait(false);

        try
        {
            File.Move(partVocal, finalVocal, overwrite: true);
            File.Move(partInstrumental, finalInstrumental, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ApiErrors.File(L.F("RunnerDownloadsNotSaved", ex.Message), ex.ToString(), ex);
        }

        stage.OutputFile = finalVocal;
        stage.State = StageRunState.Done;
        stage.LastError = null;
        stage.UpdatedAtUtc = DateTime.UtcNow;
        SaveCheckpoint(workDir, checkpoint);
        onLog(L.F("RunnerIntermediateOutputs", finalVocal, finalInstrumental));
    }

    private async Task FinalizeVocalAsync(
        ChainStep step,
        StageCheckpoint stage,
        SeparationStatus status,
        string workDir,
        SongCheckpoint checkpoint,
        AppSettings config,
        ApiCallOptions callOptions,
        int index,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var vocalFile = StemSelector.SelectVocals(status.Files, step.SepType);
        onLog(L.F("RunnerDownloadWillBe", vocalFile.DisplayLabel));
        var finalVocal = Path.Combine(workDir, step.StageFile);
        var partVocal = finalVocal + ".part";

        await DownloadCheckedAsync(vocalFile, partVocal, workDir, config, callOptions, index, step, onProgress, onLog, ct).ConfigureAwait(false);
        try
        {
            File.Move(partVocal, finalVocal, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ApiErrors.File(L.F("RunnerDownloadNotSaved", ex.Message), ex.ToString(), ex);
        }

        stage.OutputFile = finalVocal;
        stage.State = StageRunState.Done;
        stage.LastError = null;
        stage.UpdatedAtUtc = DateTime.UtcNow;
        SaveCheckpoint(workDir, checkpoint);
        onLog(L.F("RunnerIntermediateOutput", finalVocal));
    }

    private async Task DownloadCheckedAsync(
        SeparationFile file,
        string partPath,
        string workDir,
        AppSettings config,
        ApiCallOptions callOptions,
        int index,
        ChainStep step,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var lastPercent = -1;
        var sw = Stopwatch.StartNew();
        try
        {
            await _api.DownloadFileAsync(
                config.Server,
                file,
                partPath,
                callOptions,
                (bytes, total) =>
                {
                    if (total is not > 0) return;
                    var fraction = Math.Min(1.0, bytes / (double)total.Value);
                    var percent = (int)(fraction * 100);
                    if (percent == lastPercent && sw.ElapsedMilliseconds < 250) return;
                    lastPercent = percent;
                    sw.Restart();
                    var stageFraction = 0.9 + 0.09 * fraction;
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.F("RunnerDownloading", percent), stageFraction, Overall(index, stageFraction)));
                },
                onLog,
                ct).ConfigureAwait(false);
        }
        catch
        {
            TryDelete(partPath);
            throw;
        }

        if (!IsValidWav(partPath))
        {
            TryDelete(partPath);
            throw ApiErrors.File(
                L.F("RunnerInvalidWav", file.DisplayLabel),
                $"invalid wav: {partPath}");
        }
    }

    private async Task PublishInstrumentalAsync(string workDir, string instrumentalOutputPath, FileInfo inputInfo, Action<string> onLog, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = Path.Combine(workDir, "demucs-instrumental.wav");
        if (!File.Exists(source))
            throw ApiErrors.File(L.T("RunnerInstrumentalMissing"), source);

        // Aynı boyutta dosya zaten yayınlanmışsa kopyalamayı atla.
        if (File.Exists(instrumentalOutputPath) && new FileInfo(instrumentalOutputPath).Length == new FileInfo(source).Length)
        {
            onLog(L.F("RunnerInstrumentalAlready", instrumentalOutputPath));
            return;
        }

        CopyAtomic(source, instrumentalOutputPath);
        onLog(L.F("RunnerInstrumentalSaved", instrumentalOutputPath));
        await Task.CompletedTask.ConfigureAwait(false);
    }

    private static void CopyAtomic(string source, string destination)
    {
        var tmp = destination + ".tmp";
        try
        {
            var dir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(source, tmp, overwrite: true);
            File.Move(tmp, destination, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            TryDelete(tmp);
            throw ApiErrors.File(L.F("RunnerOutputWriteFailed", destination, ex.Message), ex.ToString(), ex);
        }
    }

    // ---------------------------------------------------------------------
    // Durum, ilerleme ve checkpoint yardımcıları
    // ---------------------------------------------------------------------

    private static void ReportServerStatus(SeparationStatus status, int index, ChainStep step, Action<PipelineProgress> onProgress)
    {
        var (fraction, message) = DescribeServerStatus(status, step);
        onProgress(new PipelineProgress(index, StageRunState.Running, message, fraction, Overall(index, fraction)));
    }

    private static (double Fraction, string Message) DescribeServerStatus(SeparationStatus status, ChainStep step)
    {
        switch (status.Status)
        {
            case "waiting":
                return (0.08, status.CurrentOrder.HasValue
                    ? L.F("RunnerStatusWaitingOrder", status.CurrentOrder.Value)
                    : L.T("RunnerStatusWaiting"));
            case "distributing":
                var ratio = status.AllChunks is > 0 && status.FinishedChunks.HasValue
                    ? Math.Clamp(status.FinishedChunks.Value / (double)status.AllChunks.Value, 0, 1)
                    : 0;
                return (0.45 + 0.3 * ratio, status.AllChunks is > 0
                    ? L.F("RunnerStatusDistributingChunks", status.FinishedChunks ?? 0, status.AllChunks)
                    : L.T("RunnerStatusDistributing"));
            case "processing":
                return (0.45, L.T("RunnerStatusProcessing"));
            case "merging":
                return (0.8, L.T("RunnerStatusMerging"));
            case "done":
                return (0.9, L.T("RunnerStatusDone"));
            case "failed":
                return (0.9, L.T("RunnerStatusFailed"));
            default:
                return (0.3, L.F("RunnerStatusOther", status.Status));
        }
    }

    private static string FailureText(SeparationStatus status) =>
        string.IsNullOrWhiteSpace(status.Message) ? L.T("RunnerUnknownError") : status.Message.Trim();

    private static double Overall(int index, double stageFraction) =>
        Math.Clamp((index + Math.Clamp(stageFraction, 0, 1)) / Chain.Steps.Count, 0, 1);

    private static bool KeepHashOnError(MvsepApiException ex) => ex.Kind is
        ApiErrorKind.Network or ApiErrorKind.Timeout or ApiErrorKind.Server or ApiErrorKind.File or ApiErrorKind.Protocol;

    private static string ShortHash(string hash) => hash.Length <= 28 ? hash : hash[..28] + "…";

    private SongCheckpoint LoadOrCreateCheckpoint(string fullInput, FileInfo inputInfo, string workDir, Action<string> onLog)
    {
        var path = Path.Combine(workDir, "checkpoint.json");
        if (File.Exists(path))
        {
            try
            {
                var cp = JsonSerializer.Deserialize<SongCheckpoint>(File.ReadAllText(path, Encoding.UTF8), CheckpointJson);
                if (cp != null && cp.MatchesSource(inputInfo))
                {
                    cp.EnsureStages();
                    var done = cp.Stages.Count(s => s.State == StageRunState.Done);
                    var active = cp.Stages.FirstOrDefault(s => s.State == StageRunState.Running && !string.IsNullOrEmpty(s.Hash));
                    if (done > 0 || active != null)
                        onLog(L.F("RunnerCheckpointFound", done, active != null ? L.F("RunnerCheckpointActive", active.Id) : ""));
                    return cp;
                }

                onLog(L.T("RunnerSourceChanged"));
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                onLog(L.F("RunnerCheckpointCorrupt", ex.Message));
            }
        }

        ResetWorkDirectory(workDir);
        var fresh = SongCheckpoint.Create(fullInput);
        SaveCheckpoint(workDir, fresh);
        return fresh;
    }

    private static void SaveCheckpoint(string workDir, SongCheckpoint checkpoint)
    {
        checkpoint.UpdatedAtUtc = DateTime.UtcNow;
        var path = Path.Combine(workDir, "checkpoint.json");
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(checkpoint, CheckpointJson), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    private static void ResetWorkDirectory(string workDir)
    {
        TryDelete(Path.Combine(workDir, "checkpoint.json"));
        foreach (var step in Chain.Steps)
        {
            TryDelete(Path.Combine(workDir, step.StageFile));
            TryDelete(Path.Combine(workDir, step.StageFile + ".part"));
        }
        TryDelete(Path.Combine(workDir, "demucs-instrumental.wav"));
        TryDelete(Path.Combine(workDir, "demucs-instrumental.wav.part"));
    }

    public static bool IsValidWav(string? path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            var info = new FileInfo(path);
            if (info.Length < 44) return false;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> header = stackalloc byte[12];
            if (fs.Read(header) != 12) return false;
            return header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F' &&
                   header[8] == (byte)'W' && header[9] == (byte)'A' && header[10] == (byte)'V' && header[11] == (byte)'E';
        }
        catch
        {
            return false;
        }
    }

    private static string SanitizeFileName(string name, int maxLength)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
            sb.Append(invalid.Contains(ch) || char.IsControl(ch) ? '_' : ch);
        var result = sb.ToString().Trim().TrimEnd('.');
        if (result.Length == 0) result = "song";
        return result.Length <= maxLength ? result : result[..maxLength];
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* geçici dosya temizlenemedi */ }
    }
}
