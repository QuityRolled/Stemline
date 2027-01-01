using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MVSepZinciri.Core;

public sealed class AppSettings
{
    public const int DefaultTimeoutSeconds = 60;
    public const int MinTimeoutSeconds = 5;
    public const int MaxTimeoutSeconds = 600;

    public string ApiKey { get; set; } = "";
    public string ServerId { get; set; } = "global";
    public int TimeoutSeconds { get; set; } = DefaultTimeoutSeconds;
    public string OutputFolder { get; set; } = "";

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
    }

    public AppSettings Clone() => new()
    {
        ApiKey = ApiKey,
        ServerId = ServerId,
        TimeoutSeconds = TimeoutSeconds,
        OutputFolder = OutputFolder,
    };
}

public static class AppPaths
{
    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MVSepZinciri");

    public static string LocalDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MVSepZinciri");

    public static string WorkRoot => Path.Combine(LocalDataDir, "work");

    public static string GetDefaultOutputFolder()
    {
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (string.IsNullOrWhiteSpace(music))
            music = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(music))
            music = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(music, "MVSep Zinciri");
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
    private readonly bool _useDpapi;

    public string FilePath => _filePath;

    public SettingsStore(string? directory = null, bool useDpapi = true)
    {
        _directory = directory ?? AppPaths.AppDataDir;
        _filePath = Path.Combine(_directory, "settings.json");
        _useDpapi = useDpapi && OperatingSystem.IsWindows();
    }

    public AppSettings Load(Action<string>? log = null)
    {
        AppSettings settings;
        try
        {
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
            };
            settings.Normalize();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or FormatException or CryptographicException)
        {
            log?.Invoke($"⚠ Ayar dosyası okunamadı ({ex.Message}). Varsayılan ayarlar kullanılacak.");
            TryBackupCorruptFile();
            settings = new AppSettings();
            settings.Normalize();
            return settings;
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
            };
            var json = JsonSerializer.Serialize(dto, JsonOptions);
            var tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log?.Invoke($"⚠ Ayarlar kaydedilemedi: {ex.Message}");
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
            var backup = _filePath + ".bozuk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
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
    }
}
