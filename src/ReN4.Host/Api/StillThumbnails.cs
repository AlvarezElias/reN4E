using ReN4.Rendering;

namespace ReN4.Host.Api;

/// <summary>
/// <c>?still=true</c> on the image endpoints of packs and profiles: the first frame as a small PNG. The caller has already
/// resolved the file under its own path rules.
/// </summary>
internal static class StillThumbnails
{
    /// <summary>Tells the editor whether the original moves: a browser cannot know that about a WebP without reading it.</summary>
    public const string AnimatedHeader = "X-ReN4-Animated";

    // A grid asks for many at once and each can hold some 200 MB: the file and the codec's copy of it (32 MB each), the
    // first frame (32 MB), the whole animation (64 MB) and a copy of the chosen frame (32 MB). Two at a time.
    private static readonly SemaphoreSlim Gate = new(2);

    public static bool Wanted(HttpContext context) =>
        string.Equals(context.Request.Query["still"].ToString(), "true", StringComparison.OrdinalIgnoreCase);

    public static async Task WriteAsync(HttpContext context, FileInfo file)
    {
        var limits = ImageLimits.Default;
        // A FIFO or a device reports length 0 and opening it could block forever.
        if (file.Length == 0)
        {
            await FailAsync(context, "La imagen está vacía o no es un archivo normal.").ConfigureAwait(false);
            return;
        }

        if (file.Length > limits.MaxInputBytes)
        {
            await FailAsync(context, "La imagen es demasiado grande.").ConfigureAwait(false);
            return;
        }

        bool animated;
        RenderResult<byte[]> still;
        await Gate.WaitAsync(context.RequestAborted).ConfigureAwait(false);
        try
        {
            var data = await File.ReadAllBytesAsync(file.FullName, context.RequestAborted).ConfigureAwait(false);
            animated = StillImage.IsAnimated(file.Name, data);
            still = StillImage.Png(data, limits);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await FailAsync(context, "No se pudo leer la imagen.").ConfigureAwait(false);
            return;
        }
        finally
        {
            Gate.Release();
        }

        if (!still.IsSuccess)
        {
            await FailAsync(context, still.Error!).ConfigureAwait(false);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "image/png";
        context.Response.ContentLength = still.Value!.Length;
        context.Response.Headers[AnimatedHeader] = animated ? "true" : "false";
        await context.Response.Body.WriteAsync(still.Value, context.RequestAborted).ConfigureAwait(false);
    }

    private static Task FailAsync(HttpContext context, string message) =>
        ApiHelpers.ErrorAsync(context, StatusCodes.Status422UnprocessableEntity, message);
}
