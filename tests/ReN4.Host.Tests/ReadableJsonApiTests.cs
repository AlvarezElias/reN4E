using System.Net;
using System.Text.Json;
using ReN4.Core.Json;

namespace ReN4.Host.Tests;

public class ReadableJsonApiTests
{
    private const string Name = "Página ñandú 🎛️";

    private static string Named(string name) => Profiles.Plain().Replace("\"name\": \"Demo\"", $"\"name\": \"{name}\"");

    [Fact]
    public async Task Guardar_un_perfil_deja_el_texto_literal_en_el_archivo_y_en_la_respuesta()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Named(Name));

        var onDisk = await File.ReadAllTextAsync(Path.Combine(host.ProfilesDirectory, "demo", "profile.json"));
        Assert.Contains(Name, onDisk);
        Assert.DoesNotContain("\\u", onDisk);

        using var response = await client.GetAsync("/api/profiles/demo");
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains(Name, raw);
        Assert.DoesNotContain("\\u", raw);
        Assert.Equal(Name, JsonDocument.Parse(raw).RootElement.GetProperty("profile").GetProperty("name").GetString());
    }

    [Fact]
    public async Task La_ida_y_vuelta_por_la_API_no_cambia_el_perfil()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        var revision = await client.CreateProfileAsync(Named(Name));

        using var get = await client.GetAsync("/api/profiles/demo");
        var profile = (await ApiClient.ReadAsync(get)).GetProperty("profile").GetRawText();
        using var put = await client.PutJsonAsync("/api/profiles/demo", profile, ifMatch: $"\"{revision}\"");
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(revision, (await ApiClient.ReadAsync(put)).GetProperty("revision").GetString());
    }

    [Fact]
    public async Task Los_caracteres_de_HTML_en_una_respuesta_van_literales_y_siempre_como_json()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Named("<b>A&B</b>"));

        using var response = await client.GetAsync("/api/profiles/demo");
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Contains("<b>A&B</b>", raw);
        Assert.Equal("<b>A&B</b>", JsonDocument.Parse(raw).RootElement.GetProperty("profile").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Un_error_con_texto_del_usuario_tambien_es_json_con_los_caracteres_literales()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();

        using var response = await client.GetAsync("/api/profiles/%3Cscript%3Eñ");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.DoesNotContain("\\u003C", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task El_historial_y_las_listas_conservan_los_acentos()
    {
        await using var host = await TestHost.StartAsync();
        var client = await host.LoginAsync();
        await client.CreateProfileAsync(Named(Name));

        using var list = await client.GetAsync("/api/profiles");
        Assert.Contains(Name, await list.Content.ReadAsStringAsync());

        using var history = await client.GetAsync("/api/profiles/demo/history");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
    }

    [Fact]
    public void Los_perfiles_que_guarda_el_host_usan_el_mismo_serializador_legible()
    {
        var profile = ProfileJson.Deserialize(Named(Name))!;
        Assert.Contains(Name, System.Text.Encoding.UTF8.GetString(ProfileJson.ToFileBytes(profile)));
    }
}
