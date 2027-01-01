using System.Text;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

public sealed class PipelineRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mvsep-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _work;
    private readonly string _out;
    private readonly string _input;

    public PipelineRunnerTests()
    {
        L.Language = AppLanguage.English;
        _work = Path.Combine(_root, "work");
        _out = Path.Combine(_root, "out");
        Directory.CreateDirectory(_root);
        _input = Path.Combine(_root, "Fist Bump.mp3");
        File.WriteAllBytes(_input, Encoding.ASCII.GetBytes("fake-mp3-input"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private AppSettings Settings() => new()
    {
        ApiKey = "super-secret-token-123",
        ServerId = "global",
        TimeoutSeconds = 30,
        OutputFolder = _out,
    };

    private static string Text(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path)[44..]);

    [Fact]
    public async Task FullPipeline_UsesVerifiedModelsAndPublishesBothWavs()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var logs = new List<string>();
        var progress = new List<PipelineProgress>();
        var ct = CancellationToken.None;

        var result = await runner.RunAsync(_input, Settings(), progress.Add, logs.Add, ct);

        Assert.True(result.Success);
        Assert.Equal([20, 138, 47], fake.CreatedRequests.Select(r => r.Step.SepType));
        Assert.Equal("0", fake.CreatedRequests[0].Step.AddOptions["add_opt1"]);
        Assert.Empty(fake.CreatedRequests[1].Step.AddOptions);
        Assert.Equal("0", fake.CreatedRequests[2].Step.AddOptions["add_opt1"]);
        Assert.All(fake.CreatedRequests, r => Assert.Equal(1, Chain.OutputFormatWav16));
        Assert.Equal(30, fake.LastCallOptions!.TimeoutSeconds);
        Assert.Equal(Chain.MaxAttempts, fake.LastCallOptions.MaxAttempts);

        // 2. ve 3. adımlar önceki adımın çıktısını girdi olarak kullanır.
        Assert.Equal(_input, fake.CreatedRequests[0].InputPath);
        Assert.NotEqual(_input, fake.CreatedRequests[1].InputPath);
        Assert.Equal("DEMUCS-VOCALS", Text(fake.CreatedRequests[1].InputPath));
        Assert.Equal("DEEFFECT-DRY-VOCALS", Text(fake.CreatedRequests[2].InputPath));

        Assert.True(File.Exists(result.VocalPath));
        Assert.True(File.Exists(result.InstrumentalPath));
        Assert.Equal(Path.Combine(_out, "Fist Bump", "Vocal.wav"), result.VocalPath);
        Assert.Equal(Path.Combine(_out, "Fist Bump", "Instrumental.wav"), result.InstrumentalPath);
        Assert.Equal("CLEAN-VOCALS", Text(result.VocalPath!));
        Assert.Equal("DEMUCS-INSTRUMENTAL", Text(result.InstrumentalPath!));
        Assert.True(PipelineRunner.IsValidWav(result.VocalPath));
        Assert.True(PipelineRunner.IsValidWav(result.InstrumentalPath));

        var last = progress[^1];
        Assert.Equal(1, last.OverallFraction, 3);
        Assert.Equal(StageRunState.Done, last.StageState);
        Assert.DoesNotContain(logs, l => l.Contains("super-secret-token-123"));
        Assert.Contains(logs, l => l.Contains("Instrumental saved"));
        Assert.Contains(logs, l => l.Contains("Vocal saved"));
    }

    [Fact]
    public async Task FailureAtDeEffect_KeepsDemucsOutputs_AndResumeSkipsFinishedStep()
    {
        var fake = new FakeMvsepApi();
        fake.FailCreateForSepTypes.Add(138);
        var runner = new PipelineRunner(fake, _work);
        var logs = new List<string>();
        var ct = CancellationToken.None;

        var ex = await Assert.ThrowsAsync<PipelineStageException>(() =>
            runner.RunAsync(_input, Settings(), _ => { }, logs.Add, ct));

        Assert.Equal("deeffect", ex.StageId);
        Assert.True(ex.CanResume);
        Assert.Contains("Stopped at DeEffect", ex.Message);
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump", "Instrumental.wav")));
        Assert.False(File.Exists(Path.Combine(_out, "Fist Bump", "Vocal.wav")));
        var workDir = runner.GetWorkDirectory(_input);
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump", "temps", "01 - Demucs4 HT.wav")));
        Assert.Contains("Saved progress: 1/3 steps done", runner.DescribeSavedProgress(_input) ?? "");
        Assert.Equal(1, fake.CreatedCount(20));

        fake.FailCreateForSepTypes.Clear();
        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, ct);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(20)); // Demucs yeniden çalıştırılmadı.
        Assert.Equal(2, fake.CreatedCount(138)); // Biri başarısız deneme, biri başarılı.
        Assert.Equal(1, fake.CreatedCount(47));
        Assert.Contains(logs, l => l.Contains("Demucs4 HT was already completed"));
        Assert.Equal("CLEAN-VOCALS", Text(result.VocalPath!));
    }

    [Fact]
    public async Task NetworkErrorWhilePolling_KeepsJobHash_AndResumeUsesSameJob()
    {
        var fake = new FakeMvsepApi();
        fake.FailStatusOnceForSepTypes.Add(20);
        var runner = new PipelineRunner(fake, _work);
        var logs = new List<string>();
        var ct = CancellationToken.None;

        var ex = await Assert.ThrowsAsync<PipelineStageException>(() =>
            runner.RunAsync(_input, Settings(), _ => { }, logs.Add, ct));

        Assert.Equal("demucs", ex.StageId);
        Assert.True(ex.CanResume);
        var hash = fake.HashFor(20);
        var workDir = runner.GetWorkDirectory(_input);
        var checkpoint = System.Text.Json.JsonSerializer.Deserialize<SongCheckpoint>(
            File.ReadAllText(Path.Combine(workDir, "checkpoint.json")),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        Assert.Equal(StageRunState.Running, checkpoint.Stage("demucs").State);
        Assert.Equal(hash, checkpoint.Stage("demucs").Hash);

        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, ct);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(20)); // Aynı iş sürdürüldü.
        Assert.Equal(1, fake.CreatedCount(138));
        Assert.Equal(1, fake.CreatedCount(47));
        Assert.Contains(logs, l => l.Contains("saved job found"));
    }

    [Fact]
    public async Task Cancel_CancelsServerJob_KeepsCheckpoint_AndResumeContinuesFromInterruptedStage()
    {
        var fake = new FakeMvsepApi();
        fake.HangForSepTypes.Add(138);
        var runner = new PipelineRunner(fake, _work);
        var logs = new List<string>();
        using var cts = new CancellationTokenSource();

        fake.OnStatusPolled = hash =>
        {
            if (hash.EndsWith("-deeffect", StringComparison.Ordinal))
                cts.Cancel();
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync(_input, Settings(), _ => { }, logs.Add, cts.Token));

        Assert.Equal(1, fake.CancelCalls);
        var deeffectHash = fake.HashFor(138);
        Assert.Equal(deeffectHash, fake.CanceledHash);
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump", "Instrumental.wav")));
        Assert.False(File.Exists(Path.Combine(_out, "Fist Bump", "Vocal.wav")));
        Assert.Contains(logs, l => l.Contains("job on the server was cancelled"));

        fake.OnStatusPolled = null;
        fake.HangForSepTypes.Remove(138);
        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(20)); // Demucs korundu.
        Assert.Equal(2, fake.CreatedCount(138)); // İptal edilen işin yerine yeni iş.
        Assert.Equal(1, fake.CreatedCount(47));
        Assert.Contains(logs, l => l.Contains("The previous job failed"));
        Assert.Equal("CLEAN-VOCALS", Text(result.VocalPath!));
    }

    [Fact]
    public async Task Cancel_WhenServerKeepsJob_ResumePollsSameHash()
    {
        var fake = new FakeMvsepApi();
        fake.HangForSepTypes.Add(138);
        var runner = new PipelineRunner(fake, _work);
        var logs = new List<string>();
        using var cts = new CancellationTokenSource();
        string? hash = null;
        fake.OnStatusPolled = h =>
        {
            if (h.EndsWith("-deeffect", StringComparison.Ordinal))
            {
                hash = h;
                fake.RejectCancelHashes.Add(h);
                cts.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            runner.RunAsync(_input, Settings(), _ => { }, logs.Add, cts.Token));

        Assert.False(string.IsNullOrEmpty(hash));
        Assert.Contains(logs, l => l.Contains("job on the server could not be cancelled"));
        Assert.Contains(logs, l => l.Contains("continue with the saved job id"));

        // Sunucu işi iptal etmeyi reddetti; iş tamamlanmış gibi davran.
        fake.HangForSepTypes.Remove(138);
        fake.OnStatusPolled = null;
        var result = await runner.RunAsync(_input, Settings(), _ => { }, _ => { }, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(138)); // Aynı hash ile tamamlandı.
        Assert.Equal("CLEAN-VOCALS", Text(result.VocalPath!));
    }

    [Fact]
    public async Task InvalidWavDownload_KeepsJobHash_AndResumeRedownloadsWithoutNewJob()
    {
        var fake = new FakeMvsepApi();
        fake.CorruptDownloadOnceForSepTypes.Add(47);
        var runner = new PipelineRunner(fake, _work);
        var logs = new List<string>();

        var ex = await Assert.ThrowsAsync<PipelineStageException>(() =>
            runner.RunAsync(_input, Settings(), _ => { }, logs.Add, CancellationToken.None));

        Assert.Equal("clean", ex.StageId);
        Assert.True(ex.CanResume);
        Assert.Contains("instead of WAV", ex.Message);
        Assert.False(File.Exists(Path.Combine(_out, "Fist Bump", "Vocal.wav")));
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump", "Instrumental.wav")));
        Assert.Equal(1, fake.CreatedCount(47));

        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(47)); // Aynı tamamlanmış işten yeniden indirildi.
        Assert.Contains(logs, l => l.Contains("saved job found"));
        Assert.Equal("CLEAN-VOCALS", Text(result.VocalPath!));
    }

    [Fact]
    public async Task ChangedSourceFile_ResetsOldCheckpoint()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        await runner.RunAsync(_input, Settings(), _ => { }, _ => { }, CancellationToken.None);

        File.WriteAllBytes(_input, Encoding.ASCII.GetBytes("changed-file-content-longer"));
        var logs = new List<string>();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(2, fake.CreatedCount(20));
        Assert.Contains(logs, l => l.Contains("source file changed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task MissingApiKey_StopsBeforeAnyNetworkCall()
    {
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);
        var settings = Settings();
        settings.ApiKey = " ";

        var ex = await Assert.ThrowsAsync<MvsepApiException>(() =>
            runner.RunAsync(_input, settings, _ => { }, _ => { }, CancellationToken.None));

        Assert.Equal(ApiErrorKind.Unauthorized, ex.Kind);
        Assert.Contains("No MVSep API key entered", ex.UserMessage);
        Assert.Empty(fake.CreatedRequests);
    }

    [Fact]
    public void SanitizeFileName_HandlesWindowsInvalidCharsTrailingDotsAndReservedNames()
    {
        Assert.Equal("name", PipelineRunner.SanitizeFileName("name. . ", 20));
        Assert.Equal("a_b_c_d_e_f_g_h", PipelineRunner.SanitizeFileName("a<b>c:d\"e|f?g*h", 30));
        Assert.Equal("_CON", PipelineRunner.SanitizeFileName("CON", 10));
        Assert.Equal("abc", PipelineRunner.SanitizeFileName("abc...def", 4));
        Assert.Equal("song", PipelineRunner.SanitizeFileName(" . . ", 10));
        Assert.Equal(32, PipelineRunner.SanitizeFileName(new string('あ', 80), 32).Length);
    }

    [Fact]
    public async Task LongUnicodeFileName_UsesShortSafeWorkFolder_AndCheckpointRoundTrips()
    {
        var longName = new string('あ', 40) + " 初音ミク [第5回プロセカULTIMATE応募楽曲] " + new string('x', 40) + ".mp3";
        var input = Path.Combine(_root, longName);
        File.WriteAllBytes(input, Encoding.ASCII.GetBytes("fake-mp3-input"));
        var fake = new FakeMvsepApi();
        var runner = new PipelineRunner(fake, _work);

        // İş klasörü kısaltılmış ve güvenli addan oluşur; aynı dosya yine aynı klasörü verir.
        var workDir = runner.GetWorkDirectory(input);
        var dirName = Path.GetFileName(workDir);
        Assert.Equal(12 + 1 + 32, dirName.Length);
        Assert.DoesNotContain(".mp3", dirName);
        Assert.DoesNotContain("初音", dirName);
        Assert.DoesNotContain(" ", dirName);
        Assert.Equal(workDir, runner.GetWorkDirectory(input));
        Assert.StartsWith(_work, workDir);

        var logs = new List<string>();
        var result = await runner.RunAsync(input, Settings(), _ => { }, logs.Add, CancellationToken.None);

        Assert.True(result.Success);
        var checkpointPath = Path.Combine(workDir, PipelineRunner.CheckpointFileName);
        Assert.True(File.Exists(checkpointPath));
        var cp = System.Text.Json.JsonSerializer.Deserialize<SongCheckpoint>(
            File.ReadAllText(checkpointPath),
            new System.Text.Json.JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
            })!;
        Assert.Equal(Path.GetFullPath(input), cp.InputPath);
        Assert.True(cp.MatchesPreset(Preset.Default));
        Assert.Equal(Path.Combine(workDir, PipelineRunner.CheckpointFileName), checkpointPath);
        Assert.DoesNotContain(logs, l => l.Contains("super-secret-token-123"));

        // Aynı şarkı ikinci kez: aynı iş klasörü ve aynı checkpoint kullanılır, işler tekrarlanmaz.
        var second = await runner.RunAsync(input, Settings(), _ => { }, _ => { }, CancellationToken.None);
        Assert.True(second.Success);
        Assert.Equal(workDir, runner.GetWorkDirectory(input));
        Assert.Equal(1, fake.CreatedCount(20));
        Assert.Equal(1, fake.CreatedCount(138));
        Assert.Equal(1, fake.CreatedCount(47));

        // İş klasörü silinmiş olsa bile checkpoint yazılırken klasör yeniden oluşturulur.
        Directory.Delete(workDir, recursive: true);
        var third = await runner.RunAsync(input, Settings(), _ => { }, _ => { }, CancellationToken.None);
        Assert.True(third.Success);
        Assert.True(Directory.Exists(workDir));
        Assert.True(File.Exists(checkpointPath));
    }

    [Fact]
    public async Task MissingInputFile_GivesClearTurkishError()
    {
        var runner = new PipelineRunner(new FakeMvsepApi(), _work);
        var ex = await Assert.ThrowsAsync<MvsepApiException>(() =>
            runner.RunAsync(Path.Combine(_root, "yok.mp3"), Settings(), _ => { }, _ => { }, CancellationToken.None));

        Assert.Equal(ApiErrorKind.File, ex.Kind);
        Assert.Contains("File not found", ex.UserMessage);
    }
}
