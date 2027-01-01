using System.Text;
using MVSepZinciri.Core;
using Xunit;

namespace MVSepZinciri.Core.Tests;

public sealed class PipelineRunnerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mvsep-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _work;
    private readonly string _out;
    private readonly string _input;

    public PipelineRunnerTests()
    {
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
        Assert.Equal("Fist Bump - Vocal.wav", Path.GetFileName(result.VocalPath));
        Assert.Equal("Fist Bump - Instrumental.wav", Path.GetFileName(result.InstrumentalPath));
        Assert.Equal("CLEAN-VOCALS", Text(result.VocalPath!));
        Assert.Equal("DEMUCS-INSTRUMENTAL", Text(result.InstrumentalPath!));
        Assert.True(PipelineRunner.IsValidWav(result.VocalPath));
        Assert.True(PipelineRunner.IsValidWav(result.InstrumentalPath));

        var last = progress[^1];
        Assert.Equal(1, last.OverallFraction, 3);
        Assert.Equal(StageRunState.Done, last.StageState);
        Assert.DoesNotContain(logs, l => l.Contains("super-secret-token-123"));
        Assert.Contains(logs, l => l.Contains("Instrumental kaydedildi"));
        Assert.Contains(logs, l => l.Contains("Vocal kaydedildi"));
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
        Assert.Contains("DeEffect adımında durdu", ex.Message);
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump - Instrumental.wav")));
        Assert.False(File.Exists(Path.Combine(_out, "Fist Bump - Vocal.wav")));
        var workDir = runner.GetWorkDirectory(_input);
        Assert.True(File.Exists(Path.Combine(workDir, "demucs-vocals.wav")));
        Assert.Contains("Kayıtlı ilerleme var: 1/3 adım tamamlandı", runner.DescribeSavedProgress(_input) ?? "");
        Assert.Equal(1, fake.CreatedCount(20));

        fake.FailCreateForSepTypes.Clear();
        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, ct);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(20)); // Demucs yeniden çalıştırılmadı.
        Assert.Equal(2, fake.CreatedCount(138)); // Biri başarısız deneme, biri başarılı.
        Assert.Equal(1, fake.CreatedCount(47));
        Assert.Contains(logs, l => l.Contains("Demucs4 HT adımı önceden tamamlanmış"));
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
        Assert.Contains(logs, l => l.Contains("kayıtlı iş bulundu"));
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
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump - Instrumental.wav")));
        Assert.False(File.Exists(Path.Combine(_out, "Fist Bump - Vocal.wav")));
        Assert.Contains(logs, l => l.Contains("Sunucudaki iş iptal edildi"));

        fake.OnStatusPolled = null;
        fake.HangForSepTypes.Remove(138);
        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(20)); // Demucs korundu.
        Assert.Equal(2, fake.CreatedCount(138)); // İptal edilen işin yerine yeni iş.
        Assert.Equal(1, fake.CreatedCount(47));
        Assert.Contains(logs, l => l.Contains("Önceki iş başarısız oldu"));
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
        Assert.Contains(logs, l => l.Contains("Sunucudaki iş iptal edilemedi"));
        Assert.Contains(logs, l => l.Contains("kayıtlı iş kimliğiyle devam edilecek"));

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
        Assert.Contains("WAV yerine", ex.Message);
        Assert.False(File.Exists(Path.Combine(_out, "Fist Bump - Vocal.wav")));
        Assert.True(File.Exists(Path.Combine(_out, "Fist Bump - Instrumental.wav")));
        Assert.Equal(1, fake.CreatedCount(47));

        logs.Clear();
        var result = await runner.RunAsync(_input, Settings(), _ => { }, logs.Add, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(1, fake.CreatedCount(47)); // Aynı tamamlanmış işten yeniden indirildi.
        Assert.Contains(logs, l => l.Contains("kayıtlı iş bulundu"));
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
        Assert.Contains(logs, l => l.Contains("kaynak dosya değişmiş", StringComparison.OrdinalIgnoreCase));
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
        Assert.Contains("API anahtarı girilmemiş", ex.UserMessage);
        Assert.Empty(fake.CreatedRequests);
    }

    [Fact]
    public async Task MissingInputFile_GivesClearTurkishError()
    {
        var runner = new PipelineRunner(new FakeMvsepApi(), _work);
        var ex = await Assert.ThrowsAsync<MvsepApiException>(() =>
            runner.RunAsync(Path.Combine(_root, "yok.mp3"), Settings(), _ => { }, _ => { }, CancellationToken.None));

        Assert.Equal(ApiErrorKind.File, ex.Kind);
        Assert.Contains("Dosya bulunamadı", ex.UserMessage);
    }
}
