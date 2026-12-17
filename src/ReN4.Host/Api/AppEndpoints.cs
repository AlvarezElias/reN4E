using ReN4.Core.Runtime;
using ReN4.Platform.MacOS;

namespace ReN4.Host.Api;

internal static class AppEndpoints
{
    private const string Preference = "apps.installed";

    public static void Map(IEndpointRouteBuilder app, HostServices services)
    {
        app.MapGet("/api/apps", async context =>
        {
            var user = services.Workspace.Current.UserId;
            var enabled = services.Database.Preferences.GetBoolean(user, Preference) == true;
            IReadOnlyList<InstalledApp> apps = [];
            if (enabled)
            {
                var scan = services.Options.AppScanner ?? InstalledApplications.List;
                apps = scan(context.RequestAborted).Select(a => new InstalledApp(a.Name, a.BundleId)).ToList();
            }

            context.Response.Headers.CacheControl = "no-store";
            await ApiHelpers.WriteJsonAsync(context, 200, new AppListResponse(enabled, apps), HostJsonContext.Default.AppListResponse);
        });

        app.MapPut("/api/apps/settings", async context =>
        {
            if (await ApiHelpers.ReadJsonAsync(context, HostJsonContext.Default.AppListSettings) is not { } settings) return;
            services.Database.Preferences.SetBoolean(services.Workspace.Current.UserId, Preference, settings.Enabled);
            await ApiHelpers.WriteJsonAsync(context, 200, settings, HostJsonContext.Default.AppListSettings);
        });
    }
}
