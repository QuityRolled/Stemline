using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stemline.Core;

/// <summary>
/// Bir preset'in adımlarını sırayla yürütür. Varsayılan preset üç adımlı zincirdir
/// (Demucs4 HT → DeEffect → DeNoise). Her adımın iş kimliği ve çıktısı diske kaydedilir;
/// hata veya iptal sonrası aynı kaynak dosya ve preset ile tekrar başlatıldığında
/// tamamlanan adımlar atlanır, yarım kalan iş kayıtlı hash üzerinden sürdürülür.
/// Yeni çıktı düzeni: &lt;çıktı kökü&gt;\&lt;şarkı adı&gt;\temps\NN - &lt;model&gt;.&lt;uzantı&gt; ve
/// final Vocal / Instrumental dosyaları şarkı klasöründe.
/// </summary>
public sealed partial class PipelineRunner
{
    public const string TempFolderName = "temps";

    private static readonly JsonSerializerOptions CheckpointJson = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly IMvsepApi _api;
    private readonly string _workRoot;
    private readonly IReadOnlyList<AlgorithmModel>? _models;

    public string WorkRoot => _workRoot;

    public PipelineRunner(IMvsepApi api, string? workRoot = null, IReadOnlyList<AlgorithmModel>? models = null)
    {
        _api = api;
        _workRoot = workRoot ?? AppPaths.WorkRoot;
        _models = models;
    }

    public const string CheckpointFileName = "checkpoint.json";

    /// <summary>
    /// Şarkının iş klasörü. Ad hash + güvenli/kısaltılmış şarkı adından oluşur; aynı dosya yolu ve preset
    /// her zaman aynı klasörü verir. Klasör oluşturma ve checkpoint yazma aynı yardımcıyı kullanır.
    /// </summary>
    public string GetWorkDirectory(string inputPath, string? presetSignature = null)
    {
        var full = Path.GetFullPath(inputPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var signature = presetSignature ?? Preset.Default.Signature;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{full.ToLowerInvariant()}|{signature}"))).ToLowerInvariant()[..12];
        var name = SanitizeFileName(Path.GetFileNameWithoutExtension(full), 32);
        return EnsureLongPath(Path.Combine(_workRoot, $"{hash}_{name}"));
    }

    /// <summary>Checkpoint dosyasının tam yolu (uzun yol öneki dahil).</summary>
    internal static string CheckpointPath(string workDir) =>
        EnsureLongPath(Path.Combine(workDir, CheckpointFileName));

    /// <summary>Windows'ta 260 karakter sınırını aşan yollar için güvenli uzun yol öneki ekler.</summary>
    internal static string EnsureLongPath(string path)
    {
        if (string.IsNullOrEmpty(path) || !OperatingSystem.IsWindows()) return path;
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
        string full;
        try { full = Path.GetFullPath(path); } catch { return path; }
        if (full.StartsWith(@"\\?\", StringComparison.Ordinal)) return full;
        if (full.Length < 240) return full;
        return full.StartsWith(@"\\", StringComparison.Ordinal)
            ? @"\\?\UNC\" + full[2..]
            : @"\\?\" + full;
    }

    /// <summary>Diskte bu şarkıya ait yarım kalmış iş varsa kısa bir açıklama döndürür.</summary>
    public string? DescribeSavedProgress(string inputPath, Preset? preset = null)
    {
        try
        {
            preset ??= Preset.Default;
            if (!File.Exists(inputPath)) return null;
            var info = new FileInfo(inputPath);
            var path = CheckpointPath(GetWorkDirectory(inputPath, preset.Signature));
            if (!File.Exists(path)) return null;
            var cp = JsonSerializer.Deserialize<SongCheckpoint>(File.ReadAllText(path, Encoding.UTF8), CheckpointJson);
            if (cp == null || !cp.MatchesSource(info) || !cp.MatchesPreset(preset)) return null;
            var total = SongCheckpoint.StepIds(preset).Count;
            var done = cp.Stages.Count(s => s.State == StageRunState.Done);
            var active = cp.Stages.Any(s => s.State == StageRunState.Running && !string.IsNullOrEmpty(s.Hash));
            if (done == 0 && !active) return null;
            return active
                ? L.F("RunnerSavedProgressResumableN", done, total)
                : L.F("RunnerSavedProgressN", done, total);
        }
        catch
        {
            return null;
        }
    }

    public Task<PipelineResult> RunAsync(
        string inputPath,
        AppSettings settings,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct) =>
        RunAsync(inputPath, settings, Preset.Default, onProgress, onLog, ct);

    public async Task<PipelineResult> RunAsync(
        string inputPath,
        AppSettings settings,
        Preset preset,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        preset ??= Preset.Default;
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

        var workDir = GetWorkDirectory(fullInput, preset.Signature);
        var outputRoot = config.OutputFolder;
        try
        {
            Directory.CreateDirectory(workDir);
            Directory.CreateDirectory(outputRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw ApiErrors.File(L.F("RunnerWorkFolder", ex.Message), ex.ToString(), ex);
        }

        onLog(L.F("RunnerProcessing", Path.GetFileName(fullInput), config.Server.Name, config.TimeoutSeconds));
        onLog(L.F("RunnerPresetActive", preset.Name));

        if (preset.Graph != null)
            return await RunGraphAsync(fullInput, inputInfo, preset, config, workDir, outputRoot, onProgress, onLog, ct).ConfigureAwait(false);

        if (preset.MvsepPresetId.HasValue)
            return await RunMvsepPresetAsync(fullInput, inputInfo, preset, config, workDir, outputRoot, onProgress, onLog, ct).ConfigureAwait(false);

        if (preset.Steps.Count == 0)
            throw new MvsepApiException(ApiErrorKind.InvalidRequest, L.T("PresetErrNoSteps"), "preset has no steps", isTransient: false);

        var checkpoint = LoadOrCreateCheckpoint(fullInput, inputInfo, preset, workDir, outputRoot, onLog);
        var songFolder = checkpoint.SongFolder;
        var tempsDir = Path.Combine(songFolder, TempFolderName);
        var stepIds = SongCheckpoint.StepIds(preset);
        var stepCount = preset.Steps.Count;
        var callOptions = new ApiCallOptions(config.TimeoutSeconds);

        try
        {
            Directory.CreateDirectory(tempsDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ApiErrors.File(L.F("RunnerWorkFolder", ex.Message), ex.ToString(), ex);
        }

        var firstStep = preset.Steps[0];
        var lastStep = preset.Steps[^1];
        var instrumentalTemp = TempStepPath(tempsDir, 0, firstStep.ModelName, firstStep.Extension, instrumental: true);
        var instrumentalOutputPath = Path.Combine(songFolder, "Instrumental" + (PresetStep.NormalizeFormat(firstStep.OutputFormat) == 2 ? ".flac" : ".wav"));
        var vocalOutputPath = Path.Combine(songFolder, "Vocal" + lastStep.Extension);

        for (var index = 0; index < stepCount; index++)
        {
            ct.ThrowIfCancellationRequested();
            var step = preset.Steps[index];
            var stepId = stepIds[index];
            var stage = checkpoint.StepAt(index);
            if (string.IsNullOrEmpty(stage.Id)) stage.Id = stepId;
            var chainStep = step.ToChainStep(stepId, TempStepPath(tempsDir, index, step.ModelName, step.Extension));
            var vocalTemp = TempStepPath(tempsDir, index, step.ModelName, step.Extension);

            // Önceki adım tamamlanmışsa ve çıktısı yerindeyse yeniden iş oluşturma.
            if (stage.State == StageRunState.Done)
            {
                if (!string.IsNullOrEmpty(stage.OutputFile) && IsValidAudio(stage.OutputFile, step.OutputFormat))
                {
                    onLog(L.F("RunnerStepAlreadyDone", chainStep.Title));
                    if (index == 0)
                    {
                        try
                        {
                            await PublishInstrumentalAsync(instrumentalTemp, instrumentalOutputPath, onLog, ct).ConfigureAwait(false);
                        }
                        catch (MvsepApiException ex)
                        {
                            onLog("✗ " + L.F("RunnerStoppedStage", chainStep.Title, ex.UserMessage));
                            throw new PipelineStageException(stepId, chainStep.Title, L.F("RunnerStoppedStage", chainStep.Title, ex.UserMessage), canResume: true, ex);
                        }
                    }
                    onProgress(new PipelineProgress(index, StageRunState.Done, L.T("RunnerStepDone"), 1, Overall(index, 1, stepCount)));
                    continue;
                }

                onLog(L.F("RunnerSavedOutputMissing", chainStep.Title));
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
                var previous = checkpoint.StepAt(index - 1);
                stageInput = previous.OutputFile;
                if (string.IsNullOrEmpty(stageInput) || !File.Exists(stageInput))
                {
                    var prevTitle = preset.Steps[index - 1].ModelName;
                    var msg = L.F("RunnerPrevOutputMissing", chainStep.Title, prevTitle);
                    onLog("✗ " + msg);
                    throw new PipelineStageException(stepId, chainStep.Title, msg, canResume: false);
                }
            }

            try
            {
                SeparationStatus? status = null;

                // 1) Yarım kalmış iş varsa önce onu sorgula.
                if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
                {
                    var resumedHash = stage.Hash;
                    onLog(L.F("RunnerResumeFound", chainStep.Title, ShortHash(resumedHash)));
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerResumeChecking"), 0.02, Overall(index, 0.02, stepCount)));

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
                        ReportServerStatus(status, index, chainStep, stepCount, onProgress);
                        status = await _api.WaitForCompletionAsync(config.Server, resumedHash, callOptions,
                            s => ReportServerStatus(s, index, chainStep, stepCount, onProgress), onLog, ct).ConfigureAwait(false);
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
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerCreatingJob"), 0.03, Overall(index, 0.03, stepCount)));
                    var newHash = await _api.CreateSeparationAsync(
                        config.Server,
                        config.ApiKey,
                        new SeparationRequest(stageInput!, chainStep),
                        callOptions,
                        onLog,
                        ct).ConfigureAwait(false);

                    stage.Hash = newHash;
                    stage.State = StageRunState.Running;
                    stage.OutputFile = null;
                    stage.LastError = null;
                    stage.UpdatedAtUtc = DateTime.UtcNow;
                    SaveCheckpoint(workDir, checkpoint);
                    onLog(L.F("RunnerJobCreated", chainStep.Title, ShortHash(newHash)));

                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerQueued"), 0.06, Overall(index, 0.06, stepCount)));
                    status = await _api.WaitForCompletionAsync(config.Server, newHash, callOptions,
                        s => ReportServerStatus(s, index, chainStep, stepCount, onProgress), onLog, ct).ConfigureAwait(false);
                }

                if (status.IsFailed)
                {
                    var reason = FailureText(status);
                    stage.State = StageRunState.Failed;
                    stage.LastError = reason;
                    stage.UpdatedAtUtc = DateTime.UtcNow;
                    SaveCheckpoint(workDir, checkpoint);
                    var msg = L.F("RunnerJobFailed", chainStep.Title, reason);
                    onLog("✗ " + msg);
                    throw new PipelineStageException(stepId, chainStep.Title, msg, canResume: false);
                }

                if (!status.IsDone)
                    throw ApiErrors.Protocol(L.F("RunnerUnexpectedStatus", status.Status));

                // 3) Çıktıları indir, biçimi doğrula ve adımı tamamlandı olarak kaydet.
                await FinalizeStepAsync(index, step, stage, status, vocalTemp, instrumentalTemp, workDir, checkpoint, config, callOptions, stepCount, onProgress, onLog, ct).ConfigureAwait(false);

                if (index == 0)
                    await PublishInstrumentalAsync(instrumentalTemp, instrumentalOutputPath, onLog, ct).ConfigureAwait(false);

                onProgress(new PipelineProgress(index, StageRunState.Done, L.T("RunnerCompleted"), 1, Overall(index, 1, stepCount)));
                onLog(L.F("RunnerStepCompleted", chainStep.Title));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
                {
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.T("RunnerCancelling"), 0.02, Overall(index, 0.02, stepCount)));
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
                var msg = L.F("RunnerStoppedStage", chainStep.Title, ex.UserMessage);
                onLog("✗ " + msg);
                if (canResume) onLog(L.T("RunnerStepsKept"));
                throw new PipelineStageException(stepId, chainStep.Title, msg, canResume, ex);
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
                var msg = L.F("RunnerStepUnexpected", chainStep.Title, ex.Message);
                onLog("✗ " + msg);
                throw new PipelineStageException(stepId, chainStep.Title, msg, canResume: stage.State == StageRunState.Done, ex);
            }
        }

        // Son adım tamamlandıktan sonra temiz vokali ve instrumental'ı şarkı klasörüne yaz.
        string? finalInstrumental = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            var lastStage = checkpoint.StepAt(stepCount - 1);
            if (string.IsNullOrEmpty(lastStage.OutputFile) || !IsValidAudio(lastStage.OutputFile, lastStep.OutputFormat))
                throw ApiErrors.File(L.T("RunnerCleanMissing"), lastStage.OutputFile ?? "");
            CopyAtomic(lastStage.OutputFile, vocalOutputPath);
            onLog(L.F("RunnerVocalSaved", vocalOutputPath));

            if (File.Exists(instrumentalTemp))
            {
                finalInstrumental = instrumentalOutputPath;
                onLog(L.F("RunnerInstrumentalSaved", instrumentalOutputPath));
            }
            else if (preset.Steps.Count > 1)
            {
                // Tek adımlı olmayan presetlerde ilk adım instrumental vermediyse yine de devam et.
                onLog(L.T("RunnerNoInstrumental"));
            }

            if (config.CleanTempsAfterRun)
            {
                TryDeleteDirectory(tempsDir);
                onLog(L.F("RunnerTempsCleaned", tempsDir));
            }

            onLog(L.F("RunnerSongFolder", songFolder));
            onProgress(new PipelineProgress(stepCount - 1, StageRunState.Done, L.T("RunnerOutputsSaved"), 1, 1));
            return PipelineResult.Completed(vocalOutputPath, finalInstrumental, songFolder);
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
            throw new PipelineStageException(stepIds[^1], lastStep.ModelName, msg, canResume: true, ex);
        }
    }

    // ---------------------------------------------------------------------
    // MVSep hesabındaki kayıtlı preset (preset_id) ile çalıştırma
    // ---------------------------------------------------------------------

    private async Task<PipelineResult> RunMvsepPresetAsync(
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
        var checkpoint = LoadOrCreateCheckpoint(fullInput, inputInfo, preset, workDir, outputRoot, onLog);
        var songFolder = checkpoint.SongFolder;
        var stage = checkpoint.StepAt(0);
        var callOptions = new ApiCallOptions(config.TimeoutSeconds);
        var title = preset.Name;
        const int total = 1;

        try
        {
            SeparationStatus? status = null;
            if (stage.State == StageRunState.Done && !string.IsNullOrEmpty(stage.OutputFile) && File.Exists(stage.OutputFile))
            {
                onLog(L.F("RunnerStepAlreadyDone", title));
                onProgress(new PipelineProgress(0, StageRunState.Done, L.T("RunnerStepDone"), 1, 1));
                return PipelineResult.Completed(stage.OutputFile!, null, songFolder);
            }

            if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
            {
                try
                {
                    status = await _api.GetStatusAsync(config.Server, stage.Hash, callOptions, ct).ConfigureAwait(false);
                }
                catch (MvsepApiException ex) when (ex.Kind == ApiErrorKind.NotFound)
                {
                    stage.Hash = null;
                    stage.State = StageRunState.Pending;
                    status = null;
                }
            }

            if (status == null)
            {
                var dummy = new ChainStep("mvsep-preset", title, 0, new Dictionary<string, string>(), title, "", Chain.OutputFormatWav16);
                onProgress(new PipelineProgress(0, StageRunState.Running, L.T("RunnerCreatingJob"), 0.03, 0.03));
                var hash = await _api.CreateSeparationAsync(
                    config.Server, config.ApiKey,
                    new SeparationRequest(fullInput, dummy, preset.MvsepPresetId),
                    callOptions, onLog, ct).ConfigureAwait(false);
                stage.Hash = hash;
                stage.State = StageRunState.Running;
                stage.OutputFile = null;
                SaveCheckpoint(workDir, checkpoint);
                onLog(L.F("RunnerJobCreated", title, ShortHash(hash)));
                status = await _api.WaitForCompletionAsync(config.Server, hash, callOptions,
                    s => ReportServerStatus(s, 0, dummy, total, onProgress), onLog, ct).ConfigureAwait(false);
            }
            else if (status.IsActive)
            {
                status = await _api.WaitForCompletionAsync(config.Server, stage.Hash!, callOptions,
                    s => ReportServerStatus(s, 0, new ChainStep("mvsep-preset", title, 0, new Dictionary<string, string>(), title, ""), total, onProgress), onLog, ct).ConfigureAwait(false);
            }

            if (status.IsFailed)
            {
                var msg = L.F("RunnerJobFailed", title, FailureText(status));
                stage.State = StageRunState.Failed;
                stage.LastError = FailureText(status);
                SaveCheckpoint(workDir, checkpoint);
                throw new PipelineStageException("mvsep-preset", title, msg, canResume: false);
            }
            if (!status.IsDone)
                throw ApiErrors.Protocol(L.F("RunnerUnexpectedStatus", status.Status));

            if (status.Files.Count == 0)
                throw ApiErrors.Protocol(L.T("StemNoFiles"), transient: true);

            string? firstPath = null;
            string? secondPath = null;
            for (var i = 0; i < status.Files.Count; i++)
            {
                var file = status.Files[i];
                var ext = SafeExtension(file);
                var label = SanitizeFileName(string.IsNullOrWhiteSpace(file.Type) ? $"Output {i + 1}" : file.Type, 60);
                var target = Path.Combine(songFolder, label + ext);
                var part = target + ".part";
                await DownloadCheckedAsync(file, part, ext, config, callOptions, 0, title, total, onProgress, onLog, ct).ConfigureAwait(false);
                File.Move(part, target, overwrite: true);
                if (i == 0) firstPath = target;
                else if (i == 1) secondPath = target;
            }

            stage.OutputFile = firstPath;
            stage.State = StageRunState.Done;
            stage.LastError = null;
            SaveCheckpoint(workDir, checkpoint);
            onLog(L.F("RunnerSongFolder", songFolder));
            onProgress(new PipelineProgress(0, StageRunState.Done, L.T("RunnerOutputsSaved"), 1, 1));
            return PipelineResult.Completed(firstPath!, secondPath, songFolder);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (stage.State == StageRunState.Running && !string.IsNullOrEmpty(stage.Hash))
            {
                SaveCheckpoint(workDir, checkpoint);
                onLog(L.T("RunnerCancelRequested"));
                await _api.CancelJobAsync(config.Server, config.ApiKey, stage.Hash, callOptions, onLog, CancellationToken.None).ConfigureAwait(false);
            }
            throw;
        }
        catch (PipelineStageException)
        {
            throw;
        }
        catch (MvsepApiException ex)
        {
            if (stage.State != StageRunState.Done)
            {
                stage.LastError = ex.UserMessage;
                if (ex.Kind == ApiErrorKind.NotFound) { stage.Hash = null; stage.State = StageRunState.Failed; }
                SaveCheckpoint(workDir, checkpoint);
            }
            var msg = L.F("RunnerStoppedStage", title, ex.UserMessage);
            onLog("✗ " + msg);
            throw new PipelineStageException("mvsep-preset", title, msg, canResume: true, ex);
        }
    }

    // ---------------------------------------------------------------------
    // Adım çıktılarını indirme / yayınlama
    // ---------------------------------------------------------------------

    private async Task FinalizeStepAsync(
        int index,
        PresetStep step,
        StageCheckpoint stage,
        SeparationStatus status,
        string vocalTemp,
        string instrumentalTemp,
        string workDir,
        SongCheckpoint checkpoint,
        AppSettings config,
        ApiCallOptions callOptions,
        int stepCount,
        Action<PipelineProgress> onProgress,
        Action<string> onLog,
        CancellationToken ct)
    {
        var title = string.IsNullOrWhiteSpace(step.ModelName) ? $"Model {step.ModelId}" : step.ModelName;
        var vocalFile = SelectPrimary(status.Files, step.ModelId, index == 0);
        SeparationFile? instrumentalFile = null;
        if (index == 0)
            instrumentalFile = TrySelectInstrumental(status.Files);

        if (index == 0 && instrumentalFile != null)
            onLog(L.F("RunnerDownloadsWillBe", vocalFile.DisplayLabel, instrumentalFile.DisplayLabel));
        else
            onLog(L.F("RunnerDownloadWillBe", vocalFile.DisplayLabel));

        var partVocal = vocalTemp + ".part";
        await DownloadCheckedAsync(vocalFile, partVocal, step.Extension, config, callOptions, index, title, stepCount, onProgress, onLog, ct).ConfigureAwait(false);
        string? partInstrumental = null;
        if (instrumentalFile != null)
        {
            partInstrumental = instrumentalTemp + ".part";
            await DownloadCheckedAsync(instrumentalFile, partInstrumental, step.Extension, config, callOptions, index, title, stepCount, onProgress, onLog, ct).ConfigureAwait(false);
        }

        try
        {
            File.Move(partVocal, vocalTemp, overwrite: true);
            if (partInstrumental != null)
                File.Move(partInstrumental, instrumentalTemp, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw ApiErrors.File(L.F("RunnerDownloadsNotSaved", ex.Message), ex.ToString(), ex);
        }

        stage.OutputFile = vocalTemp;
        stage.State = StageRunState.Done;
        stage.LastError = null;
        stage.UpdatedAtUtc = DateTime.UtcNow;
        SaveCheckpoint(workDir, checkpoint);
        if (partInstrumental != null)
            onLog(L.F("RunnerIntermediateOutputs", vocalTemp, instrumentalTemp));
        else
            onLog(L.F("RunnerIntermediateOutput", vocalTemp));
    }

    /// <summary>
    /// Adımın ana çıktısını seçer: önce bilinen vokal/dry stem'ler, bulunamazsa ilk dosya.
    /// Böylece vokal olmayan modeller (davul, bas, MIDI, deneysel...) de zincire eklenebilir.
    /// </summary>
    private static SeparationFile SelectPrimary(IReadOnlyList<SeparationFile> files, int sepType, bool firstStep)
    {
        if (files.Count == 0)
            throw ApiErrors.Protocol(L.T("StemNoFiles"), transient: true);
        if (files.Count == 1) return files[0];
        try
        {
            return StemSelector.SelectVocals(files, sepType);
        }
        catch (MvsepApiException) when (!firstStep)
        {
            return files[0];
        }
        catch (MvsepApiException)
        {
            // İlk adımda da uygun vokal yoksa instrumental dışındaki ilk dosyayı kullan.
            var inst = TrySelectInstrumental(files);
            var candidate = files.FirstOrDefault(f => !ReferenceEquals(f, inst));
            if (candidate != null) return candidate;
            throw;
        }
    }

    private static SeparationFile? TrySelectInstrumental(IReadOnlyList<SeparationFile> files)
    {
        try
        {
            return files.Count == 0 ? null : StemSelector.SelectInstrumental(files);
        }
        catch (MvsepApiException)
        {
            return null;
        }
    }

    private async Task DownloadCheckedAsync(
        SeparationFile file,
        string partPath,
        string extension,
        AppSettings config,
        ApiCallOptions callOptions,
        int index,
        string title,
        int stepCount,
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
                    onProgress(new PipelineProgress(index, StageRunState.Running, L.F("RunnerDownloading", percent), stageFraction, Overall(index, stageFraction, stepCount)));
                },
                onLog,
                ct).ConfigureAwait(false);
        }
        catch
        {
            TryDelete(partPath);
            throw;
        }

        if (!IsValidAudio(partPath, extension))
        {
            TryDelete(partPath);
            throw ApiErrors.File(
                L.F("RunnerInvalidFormat", extension == ".flac" ? "FLAC" : "WAV", file.DisplayLabel),
                $"invalid audio: {partPath}");
        }
    }

    private async Task PublishInstrumentalAsync(string source, string instrumentalOutputPath, Action<string> onLog, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!File.Exists(source))
        {
            onLog(L.T("RunnerNoInstrumental"));
            return;
        }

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
    // Çıktı düzeni
    // ---------------------------------------------------------------------

    public static string TempStepPath(string tempsDir, int stepIndex, string? modelName, string extension, bool instrumental = false)
    {
        var model = SanitizeFileName(string.IsNullOrWhiteSpace(modelName) ? "model" : modelName, 60);
        var suffix = instrumental ? " (instrumental)" : "";
        return Path.Combine(tempsDir, $"{stepIndex + 1:00} - {model}{suffix}{extension}");
    }

    /// <summary>Şarkı için çakışmayan klasör seçer: &lt;kök&gt;\&lt;ad&gt;, doluysa "&lt;ad&gt; (2)", ...</summary>
    public static string ResolveSongFolder(string outputRoot, string baseName)
    {
        var safe = SanitizeFileName(baseName, 80);
        var candidate = Path.Combine(outputRoot, safe);
        var n = 2;
        while (Directory.Exists(candidate) && Directory.EnumerateFileSystemEntries(candidate).Any())
        {
            candidate = Path.Combine(outputRoot, $"{safe} ({n})");
            n++;
            if (n > 9999) break;
        }
        return candidate;
    }

    // ---------------------------------------------------------------------
    // Durum, ilerleme ve checkpoint yardımcıları
    // ---------------------------------------------------------------------

    private static void ReportServerStatus(SeparationStatus status, int index, ChainStep step, int stepCount, Action<PipelineProgress> onProgress)
    {
        var (fraction, message) = DescribeServerStatus(status, step);
        onProgress(new PipelineProgress(index, StageRunState.Running, message, fraction, Overall(index, fraction, stepCount)));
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

    private static double Overall(int index, double stageFraction, int stepCount) =>
        Math.Clamp((index + Math.Clamp(stageFraction, 0, 1)) / Math.Max(1, stepCount), 0, 1);

    private static bool KeepHashOnError(MvsepApiException ex) => ex.Kind is
        ApiErrorKind.Network or ApiErrorKind.Timeout or ApiErrorKind.Server or ApiErrorKind.File or ApiErrorKind.Protocol;

    private static string ShortHash(string hash) => hash.Length <= 28 ? hash : hash[..28] + "…";

    private SongCheckpoint LoadOrCreateCheckpoint(
        string fullInput,
        FileInfo inputInfo,
        Preset preset,
        string workDir,
        string outputRoot,
        Action<string> onLog)
    {
        var path = CheckpointPath(workDir);
        if (File.Exists(path))
        {
            try
            {
                var cp = JsonSerializer.Deserialize<SongCheckpoint>(File.ReadAllText(path, Encoding.UTF8), CheckpointJson);
                if (cp != null && cp.MatchesSource(inputInfo) && cp.MatchesPreset(preset) &&
                    !string.IsNullOrEmpty(cp.SongFolder) && Directory.Exists(cp.SongFolder))
                {
                    var stepIds = SongCheckpoint.StepIds(preset);
                    while (cp.Stages.Count < stepIds.Count)
                        cp.Stages.Add(new StageCheckpoint { Id = stepIds[cp.Stages.Count] });
                    var done = cp.Stages.Count(s => s.State == StageRunState.Done);
                    var active = cp.Stages.FirstOrDefault(s => s.State == StageRunState.Running && !string.IsNullOrEmpty(s.Hash));
                    if (done > 0 || active != null)
                        onLog(L.F("RunnerCheckpointFoundN", done, stepIds.Count, active != null ? L.F("RunnerCheckpointActive", active.Id) : ""));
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
        var fresh = SongCheckpoint.Create(fullInput, preset);
        fresh.SongFolder = ResolveSongFolder(outputRoot, Path.GetFileNameWithoutExtension(fullInput));
        SaveCheckpoint(workDir, fresh);
        return fresh;
    }

    private static void SaveCheckpoint(string workDir, SongCheckpoint checkpoint)
    {
        checkpoint.UpdatedAtUtc = DateTime.UtcNow;
        // Klasör adı GetWorkDirectory ile aynıdır; yoksa (ör. kullanıcı sildiyse) yeniden oluştur.
        Directory.CreateDirectory(workDir);
        var path = CheckpointPath(workDir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(checkpoint, CheckpointJson), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    private static void ResetWorkDirectory(string workDir)
    {
        TryDelete(CheckpointPath(workDir));
    }

    public static bool IsValidAudio(string? path, string formatOrExtension)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            var info = new FileInfo(path);
            if (info.Length < 12) return false;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> header = stackalloc byte[12];
            if (fs.Read(header) != 12) return false;

            var isFlac = string.Equals(formatOrExtension, ".flac", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(formatOrExtension, "flac", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(formatOrExtension, "2", StringComparison.OrdinalIgnoreCase);
            if (isFlac)
                return header[0] == (byte)'f' && header[1] == (byte)'L' && header[2] == (byte)'a' && header[3] == (byte)'C';

            return info.Length >= 44 &&
                   header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F' &&
                   header[8] == (byte)'W' && header[9] == (byte)'A' && header[10] == (byte)'V' && header[11] == (byte)'E';
        }
        catch
        {
            return false;
        }
    }

    public static bool IsValidAudio(string? path, int outputFormat) =>
        IsValidAudio(path, outputFormat == 2 ? ".flac" : ".wav");

    public static bool IsValidWav(string? path) => IsValidAudio(path, ".wav");

    private static string SafeExtension(SeparationFile file)
    {
        var fromDownload = Path.GetExtension(file.Download);
        if (fromDownload.Equals(".flac", StringComparison.OrdinalIgnoreCase)) return ".flac";
        if (fromDownload.Equals(".wav", StringComparison.OrdinalIgnoreCase)) return ".wav";
        var fromUrl = Path.GetExtension(Uri.TryCreate(file.Url, UriKind.Absolute, out var u) ? u.LocalPath : "");
        if (fromUrl.Equals(".flac", StringComparison.OrdinalIgnoreCase)) return ".flac";
        return ".wav";
    }

    public static string SanitizeFileName(string name, int maxLength)
    {
        // Windows'ta geçersiz adlar her platformda aynı biçimde temizlenir (testler Linux'ta da aynı sonucu verir).
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars())
        {
            '<', '>', ':', '"', '/', '\\', '|', '?', '*',
        };
        var sb = new StringBuilder(name?.Length ?? 0);
        foreach (var ch in name ?? "")
            sb.Append(invalid.Contains(ch) || char.IsControl(ch) ? '_' : ch);
        var result = sb.ToString().Trim().TrimEnd('.', ' ');
        if (result.Length == 0) result = "song";
        if (result.Length > maxLength)
        {
            result = result[..maxLength].TrimEnd('.', ' ');
            if (result.Length == 0) result = "song";
        }
        // Windows'ta ayrılmış aygıt adları (CON, PRN, AUX, NUL, COM1.., LPT1..) sonunda nokta/boşlukla da sorun çıkarır.
        var stem = result.Split('.')[0].Trim();
        if (ReservedDeviceNames.Contains(stem)) result = "_" + result;
        return result;
    }

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* geçici dosya temizlenemedi */ }
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch { /* geçici klasör temizlenemedi */ }
    }
}
