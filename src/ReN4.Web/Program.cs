using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using ReN4.Web;
using ReN4.Web.Api;
using ReN4.Web.Editing;
using ReN4.Web.Live;
using ReN4.Web.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var baseAddress = new Uri(builder.HostEnvironment.BaseAddress);
builder.Services.AddSingleton(new HttpClient { BaseAddress = baseAddress });
builder.Services.AddSingleton<ApiClient>();
builder.Services.AddSingleton<LiveState>();
builder.Services.AddSingleton(sp => new LiveConnection(LiveConnection.EventsUri(baseAddress), sp.GetRequiredService<LiveState>()));
builder.Services.AddSingleton<AppState>();
builder.Services.AddScoped<ProfileSession>(sp => new ProfileSession(sp.GetRequiredService<ApiClient>()));
builder.Services.AddSingleton<ShortcutService>();
builder.Services.AddSingleton<ProfileThumbnails>();

await builder.Build().RunAsync();
