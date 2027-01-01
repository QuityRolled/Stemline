using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Stemline.Core;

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

/// <summary>Kullanıcıya gösterilecek yerelleştirilmiş mesajı ve teknik ayrıntıyı birlikte taşır.</summary>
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
        L.F("ApiTimeout", timeoutSeconds, host),
        $"timeout after {timeoutSeconds}s host={host}",
        isTransient: true,
        inner);

    public static MvsepApiException Network(string host, Exception inner, int timeoutSeconds)
    {
        var socket = FindInner<SocketException>(inner);
        var friendly = socket?.SocketErrorCode switch
        {
            SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => L.T("ApiDnsFail"),
            SocketError.ConnectionRefused => L.T("ApiConnRefused"),
            SocketError.TimedOut => L.F("ApiNoResponse", timeoutSeconds),
            SocketError.NetworkDown or SocketError.NetworkUnreachable or SocketError.HostUnreachable => L.T("ApiNetworkUnreachable"),
            _ => L.T("ApiConnFailed"),
        };

        return new MvsepApiException(
            ApiErrorKind.Network,
            L.F("ApiNetwork", host, friendly),
            $"host={host}; {socket?.SocketErrorCode.ToString() ?? inner.GetType().Name}: {inner.Message}",
            isTransient: true,
            inner);
    }

    public static MvsepApiException Unauthorized(string? detail = null) => new(
        ApiErrorKind.Unauthorized,
        L.T("ApiUnauthorized"),
        detail ?? "HTTP 401",
        isTransient: false);

    public static MvsepApiException ServerError(int status, string? detail) => new(
        ApiErrorKind.Server,
        L.F("ApiServerError", status),
        $"HTTP {status}: {detail}",
        isTransient: true);

    public static MvsepApiException Protocol(string detail, bool transient = false, Exception? inner = null) => new(
        ApiErrorKind.Protocol,
        transient ? L.T("ApiProtocolTransient") : L.T("ApiProtocol"),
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
                ? L.T("ApiBadRequestNoMessage")
                : L.F("ApiBadRequest", apiMessage);
            return new MvsepApiException(ApiErrorKind.InvalidRequest, user, detail, isTransient: false);
        }

        if (code == 404)
            return new MvsepApiException(ApiErrorKind.NotFound, L.T("ApiNotFound"), detail, false);

        if (code == 408)
            return Timeout(host, timeoutSeconds);

        if (code == 413)
            return new MvsepApiException(ApiErrorKind.InvalidRequest, L.T("ApiTooLarge"), detail, false);

        if (code == 429)
            return new MvsepApiException(ApiErrorKind.Server, L.T("ApiRateLimited"), detail, true);

        if (code >= 500)
            return ServerError(code, apiMessage);

        var suffix = string.IsNullOrWhiteSpace(apiMessage) ? "." : ": " + apiMessage;
        return new MvsepApiException(ApiErrorKind.Unknown, L.F("ApiHttpFailed", code, suffix), detail, false);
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
