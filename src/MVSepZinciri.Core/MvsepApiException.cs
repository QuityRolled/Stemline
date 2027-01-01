using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace MVSepZinciri.Core;

public enum ApiErrorKind
{
    Network,
    Timeout,
    Unauthorized,
    InvalidRequest,
    NotFound,
    Server,
    Protocol,
    File,
    Unknown,
}

/// <summary>Kullanıcıya gösterilecek Türkçe mesajı ve teknik ayrıntıyı birlikte taşır.</summary>
public sealed class MvsepApiException : Exception
{
    public ApiErrorKind Kind { get; }
    public bool IsTransient { get; }
    public string UserMessage { get; }
    public string Detail { get; }

    public MvsepApiException(ApiErrorKind kind, string userMessage, string detail, bool isTransient, Exception? inner = null)
        : base(userMessage, inner)
    {
        Kind = kind;
        UserMessage = userMessage;
        Detail = detail;
        IsTransient = isTransient;
    }
}

public static class ApiErrors
{
    public static MvsepApiException Timeout(string host, int timeoutSeconds, Exception? inner = null) => new(
        ApiErrorKind.Timeout,
        $"Bağlantı zaman aşımına uğradı ({timeoutSeconds} sn). Sunucu: {host}. " +
        "Bağlantıyı test edip başka bir sunucu seçin veya zaman aşımını artırın.",
        $"timeout after {timeoutSeconds}s host={host}",
        isTransient: true,
        inner);

    public static MvsepApiException Network(string host, Exception inner, int timeoutSeconds)
    {
        var socket = FindInner<SocketException>(inner);
        var friendly = socket?.SocketErrorCode switch
        {
            SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain =>
                "Sunucu adı çözümlenemedi. İnternet bağlantınızı veya DNS ayarlarınızı kontrol edin.",
            SocketError.ConnectionRefused =>
                "Sunucu bağlantıyı reddetti.",
            SocketError.TimedOut =>
                $"Sunucu {timeoutSeconds} saniye içinde yanıt vermedi.",
            SocketError.NetworkDown or SocketError.NetworkUnreachable or SocketError.HostUnreachable =>
                "Ağ bağlantısı yok veya sunucuya ulaşılamıyor.",
            _ => "Bağlantı kurulamadı. İnternet bağlantınızı kontrol edin.",
        };

        return new MvsepApiException(
            ApiErrorKind.Network,
            $"Sunucuya bağlanılamadı ({host}). {friendly}",
            $"host={host}; {socket?.SocketErrorCode.ToString() ?? inner.GetType().Name}: {inner.Message}",
            isTransient: true,
            inner);
    }

    public static MvsepApiException Unauthorized(string? detail = null) => new(
        ApiErrorKind.Unauthorized,
        "API anahtarı geçersiz veya yetkisiz (401). 'Ayarlar' düğmesinden anahtarınızı kontrol edin.",
        detail ?? "HTTP 401",
        isTransient: false);

    public static MvsepApiException ServerError(int status, string? detail) => new(
        ApiErrorKind.Server,
        $"MVSep sunucusu geçici bir hata döndürdü (HTTP {status}). Birkaç saniye sonra tekrar denenecek.",
        $"HTTP {status}: {detail}",
        isTransient: true);

    public static MvsepApiException Protocol(string detail, bool transient = false, Exception? inner = null) => new(
        ApiErrorKind.Protocol,
        transient
            ? "MVSep'ten beklenen yanıt alınamadı. Bağlantı kesilmiş olabilir; tekrar denenecek."
            : "MVSep'ten beklenen yanıt alınamadı. Lütfen tekrar deneyin.",
        detail,
        isTransient: transient,
        inner);

    public static MvsepApiException File(string message, string detail, Exception? inner = null) => new(
        ApiErrorKind.File, message, detail, isTransient: false, inner);

    public static MvsepApiException FromHttp(HttpStatusCode statusCode, string? responseBody, string host, int timeoutSeconds)
    {
        var code = (int)statusCode;
        var apiMessage = TryReadApiMessage(responseBody);
        var detail = $"HTTP {code}{(string.IsNullOrWhiteSpace(apiMessage) ? "" : ": " + apiMessage)}";

        if (code == 400 || code == 401)
        {
            if (code == 401 || LooksLikeAuthError(apiMessage))
                return Unauthorized(detail);

            var user = string.IsNullOrWhiteSpace(apiMessage)
                ? "MVSep isteği reddetti (HTTP 400). Dosya biçimi, boyutu veya model parametreleri geçersiz olabilir."
                : $"MVSep isteği reddetti (HTTP 400): {apiMessage}";
            return new MvsepApiException(ApiErrorKind.InvalidRequest, user, detail, isTransient: false);
        }

        if (code == 404)
            return new MvsepApiException(ApiErrorKind.NotFound, "MVSep'te istenen kayıt bulunamadı (HTTP 404).", detail, false);

        if (code == 408)
            return Timeout(host, timeoutSeconds);

        if (code == 413)
            return new MvsepApiException(
                ApiErrorKind.InvalidRequest,
                "Dosya MVSep'in boyut sınırından büyük (HTTP 413). Daha küçük bir dosya deneyin.",
                detail, false);

        if (code == 429)
            return new MvsepApiException(
                ApiErrorKind.Server,
                "MVSep istek sınırına ulaşıldı (HTTP 429). Kısa bir süre sonra tekrar denenecek.",
                detail, true);

        if (code >= 500)
            return ServerError(code, apiMessage);

        return new MvsepApiException(
            ApiErrorKind.Unknown,
            $"MVSep isteği başarısız oldu (HTTP {code}){(string.IsNullOrWhiteSpace(apiMessage) ? "." : ": " + apiMessage)}",
            detail, false);
    }

    public static string TryReadApiMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            foreach (var path in new[] { "data.message", "message", "error", "data.error" })
            {
                if (TryGetPath(root, path, out var el) && el.ValueKind == JsonValueKind.String)
                    return Clean(el.GetString());
            }
        }
        catch (JsonException)
        {
            // Gövde JSON değil; kısa bir metin parçası göster.
        }
        var text = body.Trim();
        return text.Length > 240 ? text[..240] + "…" : text;
    }

    public static bool TryGetPath(JsonElement root, string path, out JsonElement value)
    {
        value = root;
        foreach (var part in path.Split('.'))
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value))
                return false;
        }
        return true;
    }

    public static T? FindInner<T>(Exception? ex) where T : Exception
    {
        while (ex != null)
        {
            if (ex is T match) return match;
            ex = ex.InnerException;
        }
        return null;
    }

    private static bool LooksLikeAuthError(string message) =>
        message.Contains("invalid api", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("api key", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("api_token", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("token", StringComparison.OrdinalIgnoreCase);

    private static string Clean(string? s) => (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
}
