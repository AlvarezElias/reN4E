using System.Net;
using ReN4.Core.Runtime;
using ReN4.Web.Api;
using ReN4.Web.Editing;
using ReN4.Web.Services;

namespace ReN4.Web.Tests;

public class ProfileThumbnailsTests
{
    private const string Document = """
        {"id":"demo","status":"loaded","revision":"r1","issues":[],"profile":{"schemaVersion":1,"id":"demo","name":"Demo",
         "knobs":{"1":{"title":"Volumen"}},
         "pages":[{"id":"a","keys":{"1,1":{"title":"Correo","icon":{"file":"assets/correo.png"}},"1,2":{"icon":{"file":"../fuera.png"}}}},
                  {"id":"b","keys":{"1,1":{"title":"Otra"}}}]}}
        """;

    private static ProfileSummary Summary(string? revision) => new() { Id = "demo", Name = "Demo", Revision = revision };

    private static (ProfileThumbnails Thumbnails, FakeHandler Handler) Create()
    {
        var handler = new FakeHandler();
        return (new(new ApiClient(new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:1/") })), handler);
    }

    [Fact]
    public async Task Draws_the_first_page_with_the_shared_knobs()
    {
        var (thumbnails, handler) = Create();
        handler.Json(HttpStatusCode.OK, Document);
        Assert.Null(thumbnails.For(Summary("r1")));

        Assert.True(await thumbnails.LoadAsync([Summary("r1")]));

        var screens = thumbnails.For(Summary("r1"))!;
        Assert.Equal(10, screens.Count(s => s.Kind == ControlKind.Key));
        Assert.Equal(4, screens.Count(s => s.Kind == ControlKind.Zone));
        Assert.Equal("Correo", screens[0].Preview.Title.Single().Text);
        Assert.Equal("/api/profiles/demo/assets/assets/correo.png", screens[0].IconUrl);
        Assert.Null(screens[1].IconUrl);
        Assert.Equal("Volumen", screens[10].Preview.Title.Single().Text);
    }

    [Fact]
    public async Task Reads_a_profile_again_only_when_it_changed()
    {
        var (thumbnails, handler) = Create();
        handler.Json(HttpStatusCode.OK, Document).Json(HttpStatusCode.OK, Document.Replace("Correo", "Agenda"));

        await thumbnails.LoadAsync([Summary("r1")]);
        Assert.False(await thumbnails.LoadAsync([Summary("r1")]));
        Assert.Single(handler.Requests);

        Assert.True(await thumbnails.LoadAsync([Summary("r2")]));
        Assert.Equal("Agenda", thumbnails.For(Summary("r2"))![0].Preview.Title.Single().Text);
    }

    [Fact]
    public async Task A_profile_that_cannot_be_read_has_no_drawing_and_is_not_asked_for_again()
    {
        var (thumbnails, handler) = Create();
        handler.Json(HttpStatusCode.OK, """{"id":"demo","status":"failed","revision":null,"issues":[],"profile":null,"raw":"{"}""");

        await thumbnails.LoadAsync([Summary(null)]);

        Assert.Empty(thumbnails.For(Summary(null))!);
        Assert.False(await thumbnails.LoadAsync([Summary(null)]));
    }

    [Fact]
    public async Task A_failed_request_keeps_the_previous_drawing()
    {
        var (thumbnails, handler) = Create();
        handler.Json(HttpStatusCode.OK, Document).Status(HttpStatusCode.InternalServerError);

        await thumbnails.LoadAsync([Summary("r1")]);
        await thumbnails.LoadAsync([Summary("r2")]);

        Assert.Equal(14, thumbnails.For(Summary("r2"))!.Count);
    }
}
