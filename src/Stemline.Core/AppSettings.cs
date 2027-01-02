using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stemline.Core;

public sealed class AppSettings
{
    public const int DefaultTimeoutSeconds = 60;
    public const int MinTimeoutSeconds = 5;
    public const int MaxTimeoutSeconds = 600;

    public string ApiKey { get; set; } = "";
    public string ServerId { get; set; } = "global";
    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;
    public string OutputFolder { get; set; } = "";

    /// <summary>Dil kodu: "en" (varsayılan) veya "tr".</summary>
    public string Language { get; set; } = "en";

    /// <summary>Başarılı işten sonra şarkı klasöründeki temps klasörünü sil.</summary>
    public bool CleanTempsAfterRun { get; set; }

    /// <summary>Günde bir kez sessiz güncelleme kontrolü yap (indirme yalnızca kullanıcı onayıyla).</summary>
    public bool AutoUpdateCheck { get; set; } = true;

    /// <summary>Son güncelleme kontrolünün UTC zamanı (ISO 8601).</summary>
    public string LastUpdateCheckUtc { get; set; } = "";

    [JsonIgnore]
    public ServerRegion Server => ServerRegion.Get(ServerId);

    public void Normalize()
    {
        ApiKey = (ApiKey ?? "").Trim();
        ServerId = ServerRegion.Get(ServerId).Id;
        TimeoutSeconds = Math.Clamp(TimeoutSeconds, MinTimeoutSeconds, MaxTimeoutSeconds);
        if (string.IsNullOrWhiteSpace(OutputFolder))
            OutputFolder = AppPaths.GetDefaultOutputFolder();
        OutputFolder = OutputFolder.Trim();
        // Eski sürümün varsayılan çıktı klasörü (Music\MVSep Zinciri) yeni varsayılana taşınır;
        // kullanıcının kendi seçtiği özel klasör korunur.
        if (AppPaths.IsLegacyDefaultOutputFolder(OutputFolder))
            OutputFolder = AppPaths.GetDefaultOutputFolder();
        Language = L.FromCode(Language) == AppLanguage.Turkish ? "tr" : "en";
        LastUpdateCheckUtc = (LastUpdateCheckUtc ?? "").Trim();
    }

    public AppSettings Clone() => new()
    {
        ApiKey = ApiKey,
        ServerId = ServerId,
        TimeoutSeconds = TimeoutSeconds,
        OutputFolder = OutputFolder,
        Language = Language,
        CleanTempsAfterRun = CleanTempsAfterRun,
        AutoUpdateCheck = AutoUpdateCheck,
        LastUpdateCheckUtc = LastUpdateCheckUtc,
    };
}

public static class AppPaths
{
    public const string AppFolderName = "Stemline";
    public const string LegacyAppFolderName = "MVSepZinciri";
    public const string LegacyDefaultOutputFolderName = "MVSep Zinciri";

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppFolderName);

    public static string LegacyAppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyAppFolderName);

    public static string LocalDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName);

    public static string WorkRoot => Path.Combine(LocalDataDir, "work");

    public static string GetDefaultOutputFolder()
    {
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (string.IsNullOrWhiteSpace(music))
            music = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(music))
            music = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(music, AppFolderName);
    }

    /// <summary>Eski sürümün varsayılan çıktı klasörü: Music\MVSep Zinciri.</summary>
    public static string GetLegacyDefaultOutputFolder()
    {
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (string.IsNullOrWhiteSpace(music))
            music = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(music))
            music = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(music, LegacyDefaultOutputFolderName);
    }

    /// <summary>Verilen çıktı klasörü eski varsayılan klasörle aynı mı?</summary>
    public static bool IsLegacyDefaultOutputFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        try
        {
            var candidate = NormalizeFolder(folder);
            return string.Equals(candidate, NormalizeFolder(GetLegacyDefaultOutputFolder()), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string NormalizeFolder(string folder)
    {
        var expanded = Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"'));
        var full = Path.GetFullPath(expanded);
        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}

/// <summary>Ayarları JSON olarak saklar. API anahtarı Windows'ta DPAPI (CurrentUser) ile şifrelenir.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _directory;
    private readonly string _filePath;
    private readonly string? _legacyDirectory;
    private readonly bool _useDpapi;

    public string FilePath => _filePath;
    public string DirectoryPath => _directory;

    public SettingsStore(string? directory = null, bool useDpapi = true, string? legacyDirectory = null)
    {
        _directory = directory ?? AppPaths.AppDataDir;
        _filePath = Path.Combine(_directory, "settings.json");
        _legacyDirectory = legacyDirectory ?? (directory == null ? AppPaths.LegacyAppDataDir : null);
        _useDpapi = useDpapi && OperatingSystem.IsWindows();
    }

    public AppSettings Load(Action<string>? log = null)
    {
        AppSettings settings;
        try
        {
            MigrateLegacySettings(log);

            if (!File.Exists(_filePath))
            {
                settings = new AppSettings();
                settings.Normalize();
                return settings;
            }

            var json = File.ReadAllText(_filePath, Encoding.UTF8);
            var dto = JsonSerializer.Deserialize<SettingsDto>(json, JsonOptions) ?? new SettingsDto();
            settings = new AppSettings
            {
                ApiKey = Unprotect(dto.ApiKeyProtected),
                ServerId = dto.ServerId ?? "global",
                TimeoutSeconds = dto.TimeoutSeconds ?? AppSettings.DefaultTimeoutSeconds,
                OutputFolder = dto.OutputFolder ?? "",
                Language = L.FromCode(dto.Language) == AppLanguage.Turkish ? "tr" : "en",
                CleanTempsAfterRun = dto.CleanTempsAfterRun ?? false,
                AutoUpdateCheck = dto.AutoUpdateCheck ?? true,
                LastUpdateCheckUtc = dto.LastUpdateCheckUtc ?? "",
            };
            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or FormatException or CryptographicException)
        {
            log?.Invoke(L.F("SettingsCorrupt", ex.Message));
            TryBackupCorruptFile();
            settings = new AppSettings();
            settings.Normalize();
            return settings;
        }
    }

    /// <summary>
    /// Yeni ayar dosyası yoksa eski MVSepZinciri klasöründeki settings.json dosyasını yeni konuma taşır.
    /// Dosya olduğu gibi taşındığı için şifreli API anahtarı korunur.
    /// </summary>
    private void MigrateLegacySettings(Action<string>? log)
    {
        if (string.IsNullOrWhiteSpace(_legacyDirectory)) return;
        if (File.Exists(_filePath)) return;

        var legacyPath = Path.Combine(_legacyDirectory!, "settings.json");
        if (!File.Exists(legacyPath)) return;

        try
        {
            Directory.CreateDirectory(_directory);
            // Önce kopyala, sonra eski dosyayı sil: taşıma yarıda kalırsa eski dosya kaybolmaz.
            File.Copy(legacyPath, _filePath, overwrite: false);
            File.Delete(legacyPath);
            log?.Invoke(L.T("SettingsMigrated"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Invoke(L.F("SettingsSaveFailed", ex.Message));
        }
    }

    public void Save(AppSettings settings, Action<string>? log = null)
    {
        settings.Normalize();
        try
        {
            Directory.CreateDirectory(_directory);
            var dto = new SettingsDto
            {
                ApiKeyProtected = Protect(settings.ApiKey),
                ServerId = settings.ServerId,
                TimeoutSeconds = settings.TimeoutSeconds,
                OutputFolder = settings.OutputFolder,
                Language = settings.Language,
                CleanTempsAfterRun = settings.CleanTempsAfterRun,
                AutoUpdateCheck = settings.AutoUpdateCheck,
                LastUpdateCheckUtc = settings.LastUpdateCheckUtc,
            };
            var json = JsonSerializer.Serialize(dto, JsonOptions);
            var tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log?.Invoke(L.F("SettingsSaveFailed", ex.Message));
            throw;
        }
    }

    private string Protect(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var bytes = Encoding.UTF8.GetBytes(value);
        if (_useDpapi && OperatingSystem.IsWindows())
        {
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            return "dpapi:" + Convert.ToBase64String(protectedBytes);
        }
        return "plain:" + Convert.ToBase64String(bytes);
    }

    private string Unprotect(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        if (value.StartsWith("dpapi:", StringComparison.Ordinal))
        {
            if (!OperatingSystem.IsWindows())
                return ""; // Başka işletim sisteminde Windows DPAPI çözülemez.
            var bytes = Convert.FromBase64String(value["dpapi:".Length..]);
            var plain = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        if (value.StartsWith("plain:", StringComparison.Ordinal))
            return Encoding.UTF8.GetString(Convert.FromBase64String(value["plain:".Length..]));
        return "";
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            if (!File.Exists(_filePath)) return;
            var backup = _filePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Move(_filePath, backup, overwrite: true);
        }
        catch
        {
            // Yedekleme başarısız olsa da uygulama varsayılanlarla açılmalı.
        }
    }

    private sealed class SettingsDto
    {
        public string? ApiKeyProtected { get; set; }
        public string? ServerId { get; set; }
        public int? TimeoutSeconds { get; set; }
        public string? OutputFolder { get; set; }
        public string? Language { get; set; }
        public bool? CleanTempsAfterRun { get; set; }
        public bool? AutoUpdateCheck { get; set; }
        public string? LastUpdateCheckUtc { get; set; }
    }
}
