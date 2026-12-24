using ReN4.Core.Runtime;
using ReN4.Platform.MacOS;
using ReN4.Rendering;

namespace ReN4.Host.Api;

internal static class AppEndpoints
{
    private const string Preference = "apps.installed";

    /// <summary>The installed apps, or null without looking at them when the user has not agreed to it.</summary>
    internal static IReadOnlyList<InstalledApp>? ReadInstalled(HostServices services, CancellationToken ct)
    {
        if (services.Database.Preferences.GetBoolean(services.Workspace.Current.UserId, Preference) != true) return null;
        var scan = services.Options.AppScanner ?? InstalledApplications.List;
        return scan(ct).Select(a => new InstalledApp(a.Name, a.BundleId)).ToList();
    }

    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        app.MapGet("/api/apps", async context =>
        {
            var apps = ReadInstalled(services, context.RequestAborted);
            context.Response.Headers.CacheControl = "no-store";
            await ApiHelpers.WriteJsonAsync(context, 200, new AppListResponse(apps is not null, apps ?? []), HostJsonContext.Default.AppListResponse);
        });

        app.MapGet("/api/apps/{id}/icon", async context =>
        {
            var id = ApiHelpers.RouteValue(context, "id")!;
            if (services.Database.Preferences.GetBoolean(services.Workspace.Current.UserId, Preference) != true)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status403Forbidden, "reN4 no tiene permiso para leer las apps instaladas.");
                return;
            }

            if ((services.Options.AppIcon ?? InstalledApplications.Icon)(id, context.RequestAborted) is not { } icon
                || AppIconImage.Compose(icon) is not { } png)
            {
                await ApiHelpers.ErrorAsync(context, StatusCodes.Status404NotFound, "Esa app no tiene un icono que reN4 pueda leer.");
                return;
            }

            context.Response.ContentType = "image/png";
            context.Response.Headers.CacheControl = "private, max-age=3600";
            await context.Response.Body.WriteAsync(png, context.RequestAborted);
        });

        app.MapPut("/api/apps/settings", async context =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.AppListSettings) is not { } settings) return;
            services.Database.Preferences.SetBoolean(services.Workspace.Current.UserId, Preference, settings.Enabled);
            await ApiHelpers.WriteJsonAsync(context, 200, settings, HostJsonContext.Default.AppListSettings);
        });
    }
}
