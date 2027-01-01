using System.Text;
using System.Text.Json;
using Stemline.Core;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Stemline.Core.Tests;

public sealed class LocalizationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stemline-loc-tests-" + Guid.NewGuid().ToString("N"));

    public LocalizationTests()
    {
        Directory.CreateDirectory(_root);
        L.Language = AppLanguage.English;
    }

    public void Dispose()
    {
        L.Language = AppLanguage.English;
        try { Directory.Delete(_root, true); } catch { }
    }

    [Fact]
    public void Defaults_AreEnglish_AndSwitchingToTurkishChangesTexts()
    {
        Assert.Equal(AppLanguage.English, L.Language);
        Assert.Equal("en", L.Code);
        Assert.Equal("Stemline", L.T("AppTitle"));
        Assert.Equal("Start separation", L.T("PrimaryStart"));
        Assert.Equal("Reachable", L.T("TestReachable"));
        Assert.Equal("Settings", L.T("SettingsButton"));

        L.Language = AppLanguage.Turkish;

        Assert.Equal("tr", L.Code);
        Assert.Equal("Stemline", L.T("AppTitle"));
        Assert.Equal("Ayrımı başlat", L.T("PrimaryStart"));
        Assert.Equal("Erişilebilir", L.T("TestReachable"));
        Assert.Equal("Ayarlar", L.T("SettingsButton"));
        Assert.Equal("Dil", L.T("LanguageLabel"));
        Assert.Contains("Dosya bulunamadı: x", L.F("RunnerMissingInput", "x"));
    }

    [Fact]
    public void EveryKey_HasEnglishAndTurkishText()
    {
        var fields = typeof(L).GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var dict = fields.First(f => f.Name == "Strings").GetValue(null) as Dictionary<string, (string En, string Tr)>;
        Assert.NotNull(dict);
        Assert.True(dict!.Count > 100);
        foreach (var (key, value) in dict)
        {
            Assert.False(string.IsNullOrWhiteSpace(value.En), $"Missing English text for {key}");
            Assert.False(string.IsNullOrWhiteSpace(value.Tr), $"Missing Turkish text for {key}");
        }
    }

    [Fact]
    public void SettingsStore_PersistsLanguage_AndDefaultsToEnglish()
    {
        var store = new SettingsStore(_root, useDpapi: false);

        var initial = store.Load();
        Assert.Equal("en", initial.Language);

        var settings = new AppSettings { ApiKey = "key-123", OutputFolder = Path.Combine(_root, "out"), Language = "tr" };
        store.Save(settings);
        var json = File.ReadAllText(store.FilePath);
        Assert.Contains("\"language\": \"tr\"", json);
        Assert.DoesNotContain("key-123", json);

        var reloaded = store.Load();
        Assert.Equal("tr", reloaded.Language);
        Assert.Equal("key-123", reloaded.ApiKey);

        // Bilinmeyen dil kodu İngilizceye döner.
        var invalid = new AppSettings { Language = "de", OutputFolder = Path.Combine(_root, "out") };
        invalid.Normalize();
        Assert.Equal("en", invalid.Language);
        Assert.Equal(AppLanguage.English, L.FromCode("xx"));
    }

    [Fact]
    public void LegacySettings_MovedToNewFolder_KeepingApiKeyAndLanguage()
    {
        var legacyDir = Path.Combine(_root, "MVSepZinciri");
        var newDir = Path.Combine(_root, "Stemline");
        var oldStore = new SettingsStore(legacyDir, useDpapi: false);
        oldStore.Save(new AppSettings
        {
            ApiKey = "legacy-secret-key",
            ServerId = "de",
            TimeoutSeconds = 75,
            OutputFolder = Path.Combine(_root, "out"),
            Language = "tr",
        });
        Assert.True(File.Exists(oldStore.FilePath));

        var logs = new List<string>();
        var store = new SettingsStore(newDir, useDpapi: false, legacyDirectory: legacyDir);
        var loaded = store.Load(logs.Add);

        Assert.Equal("legacy-secret-key", loaded.ApiKey);
        Assert.Equal("de", loaded.ServerId);
        Assert.Equal(75, loaded.TimeoutSeconds);
        Assert.Equal("tr", loaded.Language);
        Assert.True(File.Exists(store.FilePath));
        Assert.False(File.Exists(oldStore.FilePath));
        Assert.Contains(logs, l => l.Contains("Old settings were moved"));
        Assert.DoesNotContain("legacy-secret-key", File.ReadAllText(store.FilePath));

        // Yeni dosya varken eski dosya oluşsa bile yeni ayarlar korunur.
        File.WriteAllText(oldStore.FilePath, "{}", Encoding.UTF8);
        var second = new SettingsStore(newDir, useDpapi: false, legacyDirectory: legacyDir);
        Assert.Equal("legacy-secret-key", second.Load().ApiKey);
        Assert.True(File.Exists(oldStore.FilePath));
    }

    [Fact]
    public void LegacySettings_OldDefaultOutputFolder_MapsToNewDefault_ButCustomFolderIsKept()
    {
        var legacyDir = Path.Combine(_root, "MVSepZinciri");
        var newDir = Path.Combine(_root, "Stemline");
        Directory.CreateDirectory(legacyDir);
        var legacyDefault = AppPaths.GetLegacyDefaultOutputFolder();
        var legacyStore = new SettingsStore(legacyDir, useDpapi: false);

        // Eski sürümün yazdığı dosya: çıktı klasörü Music\MVSep Zinciri. Save() normalizes old defaults,
        // so write the raw legacy JSON like the old version did.
        File.WriteAllText(legacyStore.FilePath,
            "{\"apiKeyProtected\":\"\",\"serverId\":\"global\",\"timeoutSeconds\":60,\"outputFolder\":"
            + JsonSerializer.Serialize(legacyDefault)
            + ",\"language\":\"en\",\"cleanTempsAfterRun\":false}", Encoding.UTF8);

        var store = new SettingsStore(newDir, useDpapi: false, legacyDirectory: legacyDir);
        var loaded = store.Load();

        Assert.Equal(AppPaths.GetDefaultOutputFolder(), loaded.OutputFolder);
        Assert.NotEqual(legacyDefault, loaded.OutputFolder);
        Assert.EndsWith("Stemline", loaded.OutputFolder);
        Assert.EndsWith("Stemline", loaded.OutputFolder);
        Assert.False(loaded.OutputFolder.Contains("MVSep Zinciri", StringComparison.OrdinalIgnoreCase));

        // Kullanıcının kendi seçtiği özel çıktı klasörü korunur.
        var custom = Path.Combine(_root, "my own output");
        var customDir = Path.Combine(_root, "StemlineCustom");
        Directory.CreateDirectory(customDir);
        var customStore = new SettingsStore(customDir, useDpapi: false);
        File.WriteAllText(customStore.FilePath,
            "{\"apiKeyProtected\":\"\",\"serverId\":\"global\",\"timeoutSeconds\":60,\"outputFolder\":"
            + JsonSerializer.Serialize(custom)
            + ",\"language\":\"en\",\"cleanTempsAfterRun\":false}", Encoding.UTF8);
        Assert.Equal(custom, customStore.Load().OutputFolder);

        // Normalize, eski varsayılanı doğrudan verilince de yeni varsayılana çevirir.
        var direct = new AppSettings { OutputFolder = legacyDefault + Path.DirectorySeparatorChar };
        direct.Normalize();
        Assert.Equal(AppPaths.GetDefaultOutputFolder(), direct.OutputFolder);
        Assert.True(AppPaths.IsLegacyDefaultOutputFolder(legacyDefault));
        Assert.False(AppPaths.IsLegacyDefaultOutputFolder(custom));
    }

    [Fact]
    public void PathsUseNewBrandFolder()
    {
        Assert.Equal("Stemline", AppPaths.AppFolderName);
        Assert.EndsWith("Stemline", AppPaths.AppDataDir);
        Assert.EndsWith("Stemline", AppPaths.LocalDataDir);
        Assert.EndsWith("Stemline", AppPaths.GetDefaultOutputFolder());
        Assert.EndsWith("MVSepZinciri", AppPaths.LegacyAppDataDir);
    }
}
