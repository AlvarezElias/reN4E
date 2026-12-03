using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ReN4.Core.Validation;
using ReN4.Host.Api;
using ReN4.Host.Profiles;

namespace ReN4.Host.Cli;

/// <summary>
/// A session with the running host, opened the way the editor does: the secret from <c>run/host.json</c> buys a
/// login code, the code becomes a cookie, and <c>/api/session</c> hands over the CSRF token.
/// The CLI talks to 127.0.0.1 only and never through a proxy.
/// </summary>
internal sealed class HostClient : IAsyncDisposable
{
    private readonly HttpClient _http;
    private readonly string _origin;
    private readonly string _csrf;

    private HostClient(HttpClient http, string origin, string csrf, string userId)
    {
        _http = http;
        _origin = origin;
        _csrf = csrf;
        UserId = userId;
    }

    /// <summary>The user the host is serving.</summary>
    public string UserId { get; }

    /// <summary>Exchanges the secret for a one-use login code. Null (with a Spanish message) when the host refuses.</summary>
    public static async Task<(string? Code, string? Error)> RequestCodeAsync(HttpClient http, string secret, CancellationToken ct)
    {
        using var body = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(new AuthCodeRequest(secret), HostJsonContext.Default.AuthCodeRequest));
        body.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var response = await http.PostAsync("/auth/code", body, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return (null, $"ren4 rechazó la solicitud (HTTP {(int)response.StatusCode}). Reinicia con \"ren4 run\".");
        }

        var issued = JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false), HostJsonContext.Default.AuthCodeResponse);
        return (issued?.Code ?? "", null);
    }

    public static HttpClient CreateHttp(int port, CookieContainer? cookies = null) =>
        new(new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = cookies is not null,
            CookieContainer = cookies ?? new CookieContainer(),
        })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
            Timeout = TimeSpan.FromSeconds(10),
        };

    public static async Task<(HostClient? Client, string? Error)> ConnectAsync(RunInfo info, string runFile, CancellationToken ct)
    {
        var http = CreateHttp(info.Port, new CookieContainer());
        try
        {
            var (code, error) = await RequestCodeAsync(http, info.Secret, ct).ConfigureAwait(false);
            if (code is null)
            {
                http.Dispose();
                return (null, error + StaleHint(info, runFile));
            }

            using (var login = await http.GetAsync("/auth?code=" + Uri.EscapeDataString(code), ct).ConfigureAwait(false))
            {
                if (login.StatusCode != HttpStatusCode.Redirect)
                {
                    http.Dispose();
                    return (null, $"ren4 no abrió la sesión (HTTP {(int)login.StatusCode}). Reinicia con \"ren4 run\"." + StaleHint(info, runFile));
                }
            }

            using var response = await http.GetAsync("/api/session", ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode
                || JsonSerializer.Deserialize(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false), HostJsonContext.Default.SessionResponse) is not { } session)
            {
                http.Dispose();
                return (null, $"ren4 no entregó los datos de la sesión (HTTP {(int)response.StatusCode})." + StaleHint(info, runFile));
            }

            return (new HostClient(http, $"http://127.0.0.1:{info.Port}", session.CsrfToken, session.UserId), null);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            http.Dispose();
            return (null, $"No se pudo contactar con ren4 en el puerto {info.Port}. ¿Sigue en ejecución?" + StaleHint(info, runFile));
        }
    }

    public Task<ServiceResult<T>> GetAsync<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, CancellationToken ct) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, path), typeInfo, ct);

    public Task<ServiceResult<T>> PostAsync<T>(string path, ReadOnlyMemory<byte> json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ReadOnlyMemoryContent(json) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TryAddWithoutValidation("Origin", _origin);
        request.Headers.TryAddWithoutValidation(Security.SecurityMiddleware.CsrfHeader, _csrf);
        return SendAsync(request, typeInfo, ct);
    }

    /// <summary>Closes the session at the host (so CLI sessions never pile up) and the connection. A failure here is not an error.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/session");
            request.Headers.TryAddWithoutValidation("Origin", _origin);
            request.Headers.TryAddWithoutValidation(Security.SecurityMiddleware.CsrfHeader, _csrf);
            using var response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
        }

        _http.Dispose();
    }

    /// <summary>What to try when the host.json points at a process that does not answer as ren4.</summary>
    public static string StaleHint(RunInfo info, string runFile) =>
        $" Si \"ren4 run\" ya no está en marcha (el PID {info.Pid} puede ser de otro programa), ciérralo o borra {runFile}.";

    private async Task<ServiceResult<T>> SendAsync<T>(HttpRequestMessage request, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo, CancellationToken ct)
    {
        using (request)
        {
            try
            {
                using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
                var bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return ServiceResult<T>.Ok(JsonSerializer.Deserialize(bytes, typeInfo)!);
                }

                var status = response.StatusCode switch
                {
                    HttpStatusCode.NotFound => ServiceStatus.NotFound,
                    HttpStatusCode.Conflict => ServiceStatus.Conflict,
                    HttpStatusCode.UnprocessableEntity => ServiceStatus.Invalid,
                    _ => ServiceStatus.BadRequest,
                };
                ErrorResponse? error = null;
                try
                {
                    error = JsonSerializer.Deserialize(bytes, HostJsonContext.Default.ErrorResponse);
                }
                catch (JsonException)
                {
                }

                return ServiceResult<T>.Fail(status, error?.Error ?? $"ren4 respondió con HTTP {(int)response.StatusCode}.", error?.Issues);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                return ServiceResult<T>.Fail(ServiceStatus.BadRequest, "Se perdió la conexión con ren4. ¿Sigue en ejecución?");
            }
        }
    }
}
