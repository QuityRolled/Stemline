namespace MVSepZinciri.Core;

public enum ApiKeyOrigin
{
    None,
    StoredSettings,
    EnvironmentSecret,
}

/// <summary>
/// Çözümlenmiş API anahtarı. <see cref="ToString"/> ve hata mesajları anahtarın kendisini asla içermez.
/// </summary>
public sealed class ResolvedApiKey
{
    public ResolvedApiKey(string value, ApiKeyOrigin origin)
    {
        Value = value ?? "";
        Origin = origin;
    }

    public string Value { get; }
    public ApiKeyOrigin Origin { get; }

    public bool HasKey => Value.Length > 0;
    public bool IsFromSecret => Origin == ApiKeyOrigin.EnvironmentSecret;

    public static ResolvedApiKey None { get; } = new("", ApiKeyOrigin.None);

    public override string ToString() => $"ResolvedApiKey(origin={Origin}, hasKey={HasKey}, length={Value.Length})";
}

/// <summary>
/// API anahtarını önce MVSEP_API_KEY ortam değişkeninden (proje Secret'ı), yoksa ayarlar dosyasındaki kayıtlı anahtardan okur.
/// Secret'tan okunan anahtar hiçbir zaman ayarlar dosyasına yazılmaz.
/// </summary>
public static class ApiKeyResolver
{
    public const string EnvironmentVariableName = "MVSEP_API_KEY";

    public static ResolvedApiKey Resolve(AppSettings settings, Func<string, string?>? readEnvironment = null)
    {
        var read = readEnvironment ?? Environment.GetEnvironmentVariable;
        string? envValue;
        try
        {
            envValue = read(EnvironmentVariableName);
        }
        catch
        {
            // Ortam değişkeni okunamazsa ayarlar dosyasındaki anahtara düşülür.
            envValue = null;
        }

        if (!string.IsNullOrWhiteSpace(envValue))
            return new ResolvedApiKey(envValue.Trim(), ApiKeyOrigin.EnvironmentSecret);

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            return new ResolvedApiKey(settings.ApiKey.Trim(), ApiKeyOrigin.StoredSettings);

        return ResolvedApiKey.None;
    }
}
