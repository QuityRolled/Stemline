using System.Text;
using System.Text.Json;
using Stemline.Core;
using Xunit;

namespace Stemline.Core.Tests;

public sealed class SettingsAndStemTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mvsep-settings-tests-" + Guid.NewGuid().ToString("N"));
    public SettingsAndStemTests()
    {
        L.Language = AppLanguage.English;
        Directory.CreateDirectory(_root);
    }
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    [Fact]
    public void Chain_MatchesCurrentMvsepApiModelsAndWavOutputFormat()
    {
        Assert.Equal([20, 138, 47], Chain.Steps.Select(s => s.SepType));
        Assert.Equal(["demucs", "deeffect", "clean"], Chain.Steps.Select(s => s.Id));
        Assert.Equal(1, Chain.OutputFormatWav16); // 1 = WAV 16-bit; 2 = FLAC 16-bit.
        Assert.Equal("0", Chain.Steps[0].AddOptions["add_opt1"]);
        Assert.Empty(Chain.Steps[1].AddOptions);
        Assert.Equal("0", Chain.Steps[2].AddOptions["add_opt1"]);
        Assert.Contains("output_format=1", Chain.Steps[0].ParametersText);
        Assert.Contains("sep_type=20", Chain.Steps[0].ParametersText);
        Assert.Contains("sep_type=138", Chain.Steps[1].ParametersText);
        Assert.Contains("sep_type=47", Chain.Steps[2].ParametersText);
    }

    [Fact]
    public void ServerRegions_DefaultIsGlobal_AndSingaporeIsStillAvailableButDeprecatedHkIsMarked()
    {
        Assert.Equal("global", ServerRegion.Get(null).Id);
        Assert.Equal("https://mvsep.com/api", ServerRegion.Get("global").BaseUrl);
        Assert.Equal("https://sg.mvsep.com/api", ServerRegion.Get("sg").BaseUrl);
        Assert.Equal("https://de.mvsep.com/api", ServerRegion.Get("de").BaseUrl);
        Assert.Equal("https://de2.mvsep.com/api", ServerRegion.Get("de2").BaseUrl);
        Assert.True(ServerRegion.Get("hk").Deprecated);
        Assert.DoesNotContain(ServerRegion.All, r => r.Host.Contains("us", StringComparison.OrdinalIgnoreCase) || r.Host.Contains("usa", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SettingsStore_RoundTripsWithoutPlainTokenInFile()
    {
        var store = new SettingsStore(_root, useDpapi: false);
        var settings = new AppSettings
        {
            ApiKey = "my-secret-api-key",
            ServerId = "de2",
            TimeoutSeconds = 9999,
            OutputFolder = Path.Combine(_root, "cikti"),
        };

        store.Save(settings);
        var json = File.ReadAllText(store.FilePath);

        Assert.DoesNotContain("my-secret-api-key", json);
        Assert.Contains("apiKeyProtected", json);
        Assert.Contains("plain:", json);

        var loaded = store.Load();
        Assert.Equal("my-secret-api-key", loaded.ApiKey);
        Assert.Equal("de2", loaded.ServerId);
        Assert.Equal(AppSettings.MaxTimeoutSeconds, loaded.TimeoutSeconds);
        Assert.Equal(Path.Combine(_root, "cikti"), loaded.OutputFolder);
    }

    [Fact]
    public void SettingsStore_NormalizesDefaults_AndRecoversFromCorruptFile()
    {
        var store = new SettingsStore(_root, useDpapi: false);
        File.WriteAllText(store.FilePath, "{bu bozuk json");
        var logs = new List<string>();

        var loaded = store.Load(logs.Add);

        Assert.Equal("global", loaded.ServerId);
        Assert.Equal(AppSettings.DefaultTimeoutSeconds, loaded.TimeoutSeconds);
        Assert.Equal("", loaded.ApiKey);
        Assert.False(string.IsNullOrWhiteSpace(loaded.OutputFolder));
        Assert.Contains(logs, l => l.Contains("Could not read the settings file"));
        Assert.Contains(Directory.GetFiles(_root), f => f.Contains(".corrupt-"));
    }

    [Fact]
    public void StemSelector_ChoosesCorrectStemsForAllThreeModels()
    {
        var demucsFiles = new[]
        {
            new SeparationFile("Drums", "u1", "song_htdemucs_drums.wav"),
            new SeparationFile("Bass", "u2", "song_htdemucs_bass.wav"),
            new SeparationFile("Other", "u3", "song_htdemucs_other.wav"),
            new SeparationFile("Vocals", "u4", "song_htdemucs_vocals.wav"),
            new SeparationFile("Instrumental", "u5", "song_htdemucs_instrumental.wav"),
        };
        Assert.Equal("Vocals", StemSelector.SelectVocals(demucsFiles, 20).Type);
        Assert.Equal("Instrumental", StemSelector.SelectInstrumental(demucsFiles).Type);

        var deeffectFiles = new[]
        {
            new SeparationFile("Other", "u6", "song_other.wav"),
            new SeparationFile("Dry vocals", "u7", "song_dry_vocals.wav"),
        };
        Assert.Equal("Dry vocals", StemSelector.SelectVocals(deeffectFiles, 138).Type);

        var denoiseFiles = new[]
        {
            new SeparationFile("Other", "u8", "song_other.wav"),
            new SeparationFile("Clean (dry)", "u9", "song_dry.wav"),
        };
        Assert.Equal("Clean (dry)", StemSelector.SelectVocals(denoiseFiles, 47).Type);
    }

    [Fact]
    public void StemSelector_SingleFile_IsUsedAsFallback_AndMissingInstrumentalThrows()
    {
        var single = new[] { new SeparationFile("", "u", "only.wav") };
        Assert.Equal("only.wav", StemSelector.SelectVocals(single, 47).Download);

        var ex = Assert.Throws<MvsepApiException>(() => StemSelector.SelectInstrumental([
            new SeparationFile("Vocals", "u1", "a.wav"),
            new SeparationFile("Other", "u2", "b.wav"),
        ]));
        Assert.Equal(ApiErrorKind.Protocol, ex.Kind);
        Assert.Contains("Instrumental output not found", ex.UserMessage);
    }

    [Fact]
    public void WavValidation_DetectsRealWavHeader()
    {
        var wav = Path.Combine(_root, "ok.wav");
        var bad = Path.Combine(_root, "bad.wav");
        File.WriteAllBytes(wav, FakeMvsepApi.MakeWav("X"));
        File.WriteAllBytes(bad, Encoding.ASCII.GetBytes("fLaC-not-a-wav-file-that-is-long-enough-to-pass-size-check"));
        Assert.True(PipelineRunner.IsValidWav(wav));
        Assert.False(PipelineRunner.IsValidWav(bad));
        Assert.False(PipelineRunner.IsValidWav(Path.Combine(_root, "missing.wav")));
    }
}
