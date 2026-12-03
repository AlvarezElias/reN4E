using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http.Features;
using ReN4.Core.Json;
using ReN4.Core.Validation;

namespace ReN4.Host.Api;

internal static class ApiHelpers
{
    public const int SmallBodyBytes = 64 * 1024;

    public static Task WriteJsonAsync<T>(HttpContext context, int status, T value, JsonTypeInfo<T> typeInfo)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        return context.Response.Body.WriteAsync(Serialize(value, typeInfo), context.RequestAborted).AsTask();
    }

    private static readonly JsonWriterOptions ReadableWriter = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// Accents and emoji go out as written, not as \u escapes. Safe because the API always answers
    /// <c>application/json</c> with <c>nosniff</c>: a browser never treats it as HTML.
    /// </summary>
    public static byte[] Serialize<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, ReadableWriter))
        {
            JsonSerializer.Serialize(writer, value, typeInfo);
        }

        return ReadableJson.RestoreEmoji(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    public static Task ErrorAsync(HttpContext context, int status, string message, IReadOnlyList<ValidationIssue>? issues = null) =>
        WriteJsonAsync(context, status, new ErrorResponse(message, issues), HostJsonContext.Default.ErrorResponse);

    public static string? RouteValue(HttpContext context, string name) =>
        context.Request.RouteValues.TryGetValue(name, out var value) ? value?.ToString() : null;

    /// <summary>
    /// Reads the body up to <paramref name="maxBytes"/>. On failure it writes the error and returns null.
    /// A body that is too large is still read (and discarded) up to a few times the limit, so the client
    /// receives the 413 instead of a reset connection.
    /// </summary>
    public static async Task<byte[]?> ReadBodyAsync(HttpContext context, int maxBytes)
    {
        var drainLimit = Math.Min((long)maxBytes * 4, 256L * 1024 * 1024);
        if (context.Request.ContentLength > drainLimit)
        {
            await ErrorAsync(context, StatusCodes.Status413PayloadTooLarge, TooLargeMessage(maxBytes)).ConfigureAwait(false);
            return null;
        }

        var feature = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = drainLimit;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        long total = 0;
        try
        {
            int read;
            while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total <= maxBytes)
                {
                    buffer.Write(chunk, 0, read);
                }
            }
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            total = long.MaxValue;
        }

        if (total > maxBytes)
        {
            await ErrorAsync(context, StatusCodes.Status413PayloadTooLarge, TooLargeMessage(maxBytes)).ConfigureAwait(false);
            return null;
        }

        return buffer.ToArray();
    }

    /// <summary>Reads a small JSON body. On failure it writes a 400 and returns null.</summary>
    public static async Task<T?> ReadJsonAsync<T>(HttpContext context, JsonTypeInfo<T> typeInfo, int maxBytes = SmallBodyBytes)
        where T : class
    {
        var bytes = await ReadBodyAsync(context, maxBytes).ConfigureAwait(false);
        if (bytes is null)
        {
            return null;
        }

        try
        {
            if (JsonSerializer.Deserialize(bytes, typeInfo) is { } value)
            {
                return value;
            }
        }
        catch (JsonException)
        {
        }

        await ErrorAsync(context, StatusCodes.Status400BadRequest, "El cuerpo de la solicitud no es un JSON válido.").ConfigureAwait(false);
        return null;
    }

    private static string TooLargeMessage(int maxBytes) =>
        $"El contenido supera el tamaño máximo permitido ({maxBytes / (1024.0 * 1024.0):0.##} MB).";
}
