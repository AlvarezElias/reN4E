using System.Security.Cryptography;
using ReN4.Core.Storage;
using ReN4.Interchange;
using ReN4.Storage;

namespace ReN4.Host.Tests;

/// <summary>"ren4 import": made-up StreamDock profiles and packages only; the real backup is never read.</summary>
public sealed class ImportCommandTests : IDisposable
{
    private readonly CliHome _home = new();
    private readonly string _source = Path.Combine(Path.GetTempPath(), "ren4-import-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _home.Dispose();
        if (Directory.Exists(_source))
        {
            Directory.Delete(_source, recursive: true);
        }
    }

    private string Profiles(string user = "owner") => Path.Combine(_home.Root, "users", user, "profiles");

    private static string Website(string title) =>
        $$"""
        { "UUID": "com.hotspot.streamdock.system.website", "ActionID": "id-ficticio", "Name": "Sitio", "Controller": "Keypad", "State": 0,
          "States": [ { "Title": "{{title}}", "TitleColor": "#ffffff", "FontSize": 12, "TitleAlignment": "bottom", "ShowTitle": true } ],
          "Settings": { "path": "https://example.org/inicio" } }
        """;

    private const string Plugin =
        """
        { "UUID": "com.mirabox.streamdock.complemento.inventado", "ActionID": "id-ficticio", "Name": "Complemento", "Controller": "Keypad", "State": 0,
          "States": [ { "Title": "Plug" } ], "Settings": {} }
        """;

    /// <summary>Creates <c>&lt;source&gt;/&lt;uuid&gt;.sdProfile</c> with a manifest and returns the source folder.</summary>
    private string StreamDockProfile(string uuid, string name, bool withUnsupported = false)
    {
        var directory = Path.Combine(_source, uuid + ".sdProfile");
        Directory.CreateDirectory(Path.Combine(directory, "Images"));
        var actions = withUnsupported
            ? $$"""{ "0,1": {{Website("Web")}}, "1,1": {{Plugin}} }"""
            : $$"""{ "0,1": {{Website("Web")}} }""";
        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            $$"""
            { "Name": "{{name}}", "Version": "1.0", "DeviceModel": "20GBA9901", "DeviceUUID": "MBox-N4E",
              "DeviceSerialNumber": "SERIE-0000", "AppIdentifier": "", "AppIdentifier0": "", "AppIdentifier1": "", "AppIdentifier2": "",
              "Pages": { "Current": "PAG-1", "Pages": [] }, "Actions": {{actions}} }
            """);
        return _source;
    }

    private static string Fingerprint(string folder) =>
        string.Join("|", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(f => Path.GetRelativePath(folder, f) + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));

    private async Task<string> PackageAsync(string profileJson, string id = "demo")
    {
        var folder = Path.Combine(_source, "paquete-origen");
        Directory.CreateDirectory(Path.Combine(folder, id));
        File.WriteAllText(Path.Combine(folder, id, "profile.json"), profileJson);
        var file = Path.Combine(_source, id + ".ren4");
        await using (var stream = File.Create(file))
        {
            var exported = await Ren4Exporter.ExportAsync(new DiskProfileFileStore(folder), [id], stream, "1.0.0");
            Assert.True(exported.Success);
        }

        return file;
    }

    // ---- usage --------------------------------------------------------------------------------

    [Fact]
    public async Task La_ayuda_general_y_la_del_comando_mencionan_import()
    {
        var general = await _home.RunAsync("--help");
        var specific = await _home.RunAsync("import", "--help");
        Assert.Contains("import", general.Out);
        Assert.Equal(0, specific.Exit);
        Assert.Contains("ren4 import streamdock <carpeta> [--dry-run]", specific.Out);
        Assert.Contains("ren4 import ren4 <archivo.ren4>", specific.Out);
        Assert.Contains("--dry-run", specific.Out);
        Assert.False(Directory.Exists(_home.Root));
    }

    [Theory]
    [InlineData]
    [InlineData("streamdock")]
    [InlineData("ren4")]
    [InlineData("otro", "algo")]
    [InlineData("streamdock", "uno", "dos")]
    public async Task Un_mal_uso_sale_con_1_y_muestra_como_se_usa(params string[] args)
    {
        var result = await _home.RunAsync(["import", .. args]);
        Assert.Equal(1, result.Exit);
        Assert.Contains("Uso: ren4 import streamdock", result.Error);
    }

    [Fact]
    public async Task Una_opcion_desconocida_sale_con_1()
    {
        var result = await _home.RunAsync("import", "streamdock", _source, "--forzar");
        Assert.Equal(1, result.Exit);
        Assert.Contains("Opción desconocida: --forzar", result.Error);
    }

    [Fact]
    public async Task Un_usuario_desconocido_sale_con_1_sin_escribir()
    {
        StreamDockProfile("a1", "Uno");
        var result = await _home.RunAsync("import", "streamdock", _source, "--user", "nadie");
        Assert.Equal(1, result.Exit);
        Assert.Contains("No existe el usuario", result.Error);
    }

    // ---- streamdock ---------------------------------------------------------------------------

    [Fact]
    public async Task Importar_streamdock_escribe_el_perfil_y_muestra_el_informe()
    {
        StreamDockProfile("a1", "Perfil Uno");

        var result = await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(0, result.Exit);
        Assert.Contains("Perfiles importados: 1", result.Out);
        Assert.Contains("Acciones: 1 convertidas, 0 con aviso, 0 no soportadas, 0 ignoradas", result.Out);
        var folder = Assert.Single(Directory.GetDirectories(Profiles()));
        Assert.True(File.Exists(Path.Combine(folder, "profile.json")));
        Assert.Contains("perfil-uno", result.Out);
        Assert.Equal(0, (await _home.RunAsync("validate", folder)).Exit);
    }

    [Fact]
    public async Task Con_acciones_no_soportadas_importa_igual_pero_sale_con_2()
    {
        StreamDockProfile("a1", "Perfil Uno", withUnsupported: true);

        var result = await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(2, result.Exit);
        Assert.Contains("1 no soportadas", result.Out);
        Assert.Contains("No soportada:", result.Out);
        Assert.Single(Directory.GetDirectories(Profiles()));
    }

    [Fact]
    public async Task El_simulacro_muestra_el_informe_sin_escribir_nada_en_perfiles()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("users");

        var result = await _home.RunAsync("import", "streamdock", _source, "--dry-run");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Simulacro: no se escribió nada", result.Out);
        Assert.Contains("Perfiles importados: 1", result.Out);
        Assert.Empty(Directory.GetDirectories(Profiles()));
        Assert.Empty(Directory.GetFiles(Profiles(), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task El_simulacro_sin_datos_previos_no_crea_nada_en_REN4_HOME()
    {
        StreamDockProfile("a1", "Perfil Uno");
        Assert.False(Directory.Exists(_home.Root));

        var result = await _home.RunAsync("import", "streamdock", _source, "--dry-run");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Simulacro: no se escribió nada", result.Out);
        Assert.Contains("Perfiles importados: 1", result.Out);
        Assert.False(Directory.Exists(_home.Root));
    }

    [Fact]
    public async Task El_simulacro_de_un_paquete_ren4_sin_datos_previos_tampoco_crea_nada()
    {
        var package = await PackageAsync(ReN4.Host.Tests.Profiles.Plain());
        Assert.False(Directory.Exists(_home.Root));

        var result = await _home.RunAsync("import", "ren4", package, "--dry-run");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Simulacro", result.Out);
        Assert.False(Directory.Exists(_home.Root));
    }

    [Fact]
    public async Task El_simulacro_sin_base_con_otro_usuario_sale_con_1_como_la_importacion_real()
    {
        StreamDockProfile("a1", "Perfil Uno");
        var dry = await _home.RunAsync("import", "streamdock", _source, "--dry-run", "--user", "ana");
        Assert.False(Directory.Exists(_home.Root));
        var real = await _home.RunAsync("import", "streamdock", _source, "--user", "ana");

        Assert.Equal(1, dry.Exit);
        Assert.Equal(real.Exit, dry.Exit);
        Assert.Contains("No existe el usuario \"ana\"", dry.Error);
    }

    [Fact]
    public async Task El_simulacro_con_un_usuario_invalido_sale_con_1_sin_crear_nada()
    {
        StreamDockProfile("a1", "Perfil Uno");
        var result = await _home.RunAsync("import", "streamdock", _source, "--dry-run", "--user", "../mal");
        Assert.Equal(1, result.Exit);
        Assert.False(Directory.Exists(_home.Root));
    }

    [Fact]
    public async Task El_simulacro_da_el_mismo_codigo_de_salida_y_el_mismo_informe_que_la_importacion()
    {
        StreamDockProfile("a1", "Perfil Uno", withUnsupported: true);

        var dry = await _home.RunAsync("import", "streamdock", _source, "--dry-run");
        var real = await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(real.Exit, dry.Exit);
        // The simulation also lists the candidates first; what follows is the same report.
        var withoutNotes = (string text) => string.Join('\n', text[text.IndexOf("Perfiles importados", StringComparison.Ordinal)..].Split('\n')
            .Where(l => !l.StartsWith("Simulacro", StringComparison.Ordinal) && !l.StartsWith("Las acciones sensibles", StringComparison.Ordinal)));
        Assert.Equal(withoutNotes(real.Out), withoutNotes(dry.Out));
    }

    [Fact]
    public async Task El_simulacro_tiene_en_cuenta_los_perfiles_que_ya_existen()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("import", "streamdock", _source);
        var before = Fingerprint(Profiles());

        var dry = await _home.RunAsync("import", "streamdock", _source, "--dry-run");

        Assert.Contains("  perfil-uno-2  Perfil Uno", dry.Out);
        Assert.Equal(before, Fingerprint(Profiles()));
    }

    [Fact]
    public async Task Importar_dos_veces_no_pisa_lo_anterior_y_renombra()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("import", "streamdock", _source);
        await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(["perfil-uno", "perfil-uno-2"], Directory.GetDirectories(Profiles()).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Nunca_modifica_el_origen_ni_con_simulacro_ni_sin_el()
    {
        StreamDockProfile("a1", "Perfil Uno", withUnsupported: true);
        File.WriteAllText(Path.Combine(_source, "a1.sdProfile", "manifest.json.A.bak"), "{}");
        var before = Fingerprint(_source);

        await _home.RunAsync("import", "streamdock", _source, "--dry-run");
        await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(before, Fingerprint(_source));
    }

    [Fact]
    public async Task Con_user_importa_en_la_carpeta_de_ese_usuario()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("users", "add", "ana", "Ana");

        var result = await _home.RunAsync("import", "streamdock", _source, "--user", "ana");

        Assert.Equal(0, result.Exit);
        Assert.Single(Directory.GetDirectories(Profiles("ana")));
        Assert.Empty(Directory.GetDirectories(Profiles("owner")));
    }

    [Fact]
    public async Task Una_carpeta_inexistente_o_sin_perfiles_sale_con_2()
    {
        var missing = await _home.RunAsync("import", "streamdock", Path.Combine(_source, "nada"));
        Directory.CreateDirectory(_source);
        var empty = await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(2, missing.Exit);
        Assert.Contains("No existe la carpeta", missing.Error);
        Assert.Equal(2, empty.Exit);
        Assert.Contains("No se encontraron perfiles de StreamDock", empty.Out);
    }

    [Fact]
    public async Task Las_acciones_sensibles_importadas_quedan_sin_aprobar_y_se_avisa()
    {
        var directory = Path.Combine(_source, "a1.sdProfile");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "manifest.json"), $$"""
            { "Name": "Terminal", "Version": "1.0", "DeviceModel": "20GBA9901", "DeviceUUID": "MBox-N4E", "DeviceSerialNumber": "Y",
              "Pages": { "Current": "P", "Pages": [] },
              "Actions": { "0,1": { "UUID": "com.hotspot.streamdock.system.open", "ActionID": "i", "Name": "Abrir", "Controller": "Keypad", "State": 0,
                "States": [ { "Title": "T" } ], "Settings": { "path": "/usr/bin/true" } } } }
            """);

        var result = await _home.RunAsync("import", "streamdock", _source);

        Assert.Contains("Acciones sensibles sin aprobar:", result.Out);
        var folder = Assert.Single(Directory.GetDirectories(Profiles()));
        var approvals = await _home.RunAsync("approve", Path.GetFileName(folder));
        Assert.DoesNotContain("[aprobada ]", approvals.Out);
    }

    // ---- StreamDock 2: familia N4, --all, --replace -------------------------------------------

    /// <summary>A profile of another device (K1 Pro) next to the N4E one.</summary>
    private void OtherDeviceProfile(string uuid, string name)
    {
        var directory = Path.Combine(_source, uuid + ".sdProfile");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "manifest.json"),
            $$"""
            { "Name": "{{name}}", "Version": "1.0", "DeviceModel": "20GBA9901", "DeviceUUID": "K1ProUS ",
              "DeviceSerialNumber": "SERIE-0001", "Pages": { "Current": "PAG-1", "Pages": [] },
              "Actions": { "0,0": {{Website("Otro")}} } }
            """);
    }

    [Fact]
    public async Task Por_defecto_solo_importa_la_familia_N4_y_avisa_de_los_omitidos_en_una_linea()
    {
        StreamDockProfile("a1", "Perfil Uno");
        OtherDeviceProfile("k1", "De otro equipo");

        var result = await _home.RunAsync("import", "streamdock", _source);

        Assert.Equal(0, result.Exit);
        Assert.Contains("Perfiles importados: 1", result.Out);
        Assert.Contains("Se omitió 1 perfil de otro equipo (K1 Pro: 1).", result.Out);
        Assert.Equal(["perfil-uno"], Directory.GetDirectories(Profiles()).Select(d => Path.GetFileName(d)!));
    }

    [Fact]
    public async Task Un_N4_Pro_no_conectado_se_ofrece_como_compatible_y_no_se_importa_por_defecto()
    {
        StreamDockProfile("a1", "Perfil Uno");
        var directory = Path.Combine(_source, "pro.sdProfile");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "manifest.json"), $$"""
            { "Name": "De fábrica Pro", "DeviceUUID": "N4Pro", "Pages": { "Current": "P", "Pages": [] },
              "Actions": { "0,1": {{Website("Web")}} } }
            """);

        var dry = await _home.RunAsync("import", "streamdock", _source, "--dry-run");
        var real = await _home.RunAsync("import", "streamdock", _source);

        Assert.Contains("[ ] De fábrica Pro  (N4 Pro;", dry.Out);
        Assert.Contains("[compatible: misma rejilla]", dry.Out);
        Assert.Equal(["perfil-uno"], Directory.GetDirectories(Profiles()).Select(d => Path.GetFileName(d)!));
        Assert.Contains("N4 Pro: 1", real.Out);
    }

    [Fact]
    public async Task Con_all_importa_tambien_los_perfiles_de_otros_equipos()
    {
        StreamDockProfile("a1", "Perfil Uno");
        OtherDeviceProfile("k1", "De otro equipo");

        var result = await _home.RunAsync("import", "streamdock", _source, "--all");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Perfiles importados: 2", result.Out);
        Assert.Equal(["de-otro-equipo", "perfil-uno"], Directory.GetDirectories(Profiles()).Select(d => Path.GetFileName(d)!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task El_simulacro_muestra_los_candidatos_con_su_equipo_y_cuales_se_importarian()
    {
        StreamDockProfile("a1", "Perfil Uno");
        OtherDeviceProfile("k1", "De otro equipo");

        var dry = await _home.RunAsync("import", "streamdock", _source, "--dry-run");
        var dryAll = await _home.RunAsync("import", "streamdock", _source, "--dry-run", "--all");

        Assert.Contains("[x] Perfil Uno  (N4E; 1 página(s), 1 tecla(s), 0 perilla(s))", dry.Out);
        Assert.Contains("[ ] De otro equipo  (K1 Pro;", dry.Out);
        Assert.Contains("[x] De otro equipo  (K1 Pro;", dryAll.Out);
        Assert.DoesNotContain("SERIE-0001", dry.Out);
        Assert.False(Directory.Exists(_home.Root));
    }

    [Fact]
    public async Task Con_replace_el_perfil_existente_se_reemplaza_y_antes_se_guarda_un_respaldo_privado()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("import", "streamdock", _source);
        var before = File.ReadAllBytes(Path.Combine(Profiles(), "perfil-uno", "profile.json"));

        var result = await _home.RunAsync("import", "streamdock", _source, "--replace");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Perfiles reemplazados: 1", result.Out);
        Assert.Equal(["perfil-uno"], Directory.GetDirectories(Profiles()).Select(d => Path.GetFileName(d)!));
        var backup = Assert.Single(Directory.GetFiles(Path.Combine(_home.Root, "backups"), "importacion-*.ren4"));
        Assert.Contains(backup, result.Out);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(backup));
        }

        // The backup is a package reN4 can import back, with the profile as it was.
        await using var stream = File.OpenRead(backup);
        var restored = await Ren4Importer.ImportAsync(stream, new DiskProfileFileStore(Path.Combine(_source, "restaurado")));
        Assert.True(restored.Success);
        Assert.Equal(before, File.ReadAllBytes(Path.Combine(_source, "restaurado", "perfil-uno", "profile.json")));
    }

    [Fact]
    public async Task Sin_replace_no_se_hace_respaldo_ni_se_toca_lo_existente()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("import", "streamdock", _source);

        await _home.RunAsync("import", "streamdock", _source);

        Assert.False(Directory.Exists(Path.Combine(_home.Root, "backups")) && Directory.GetFiles(Path.Combine(_home.Root, "backups"), "*.ren4").Length > 0);
    }

    [Fact]
    public async Task El_simulacro_con_replace_no_escribe_ni_el_respaldo()
    {
        StreamDockProfile("a1", "Perfil Uno");
        await _home.RunAsync("import", "streamdock", _source);
        var before = Fingerprint(Profiles());

        var result = await _home.RunAsync("import", "streamdock", _source, "--dry-run", "--replace");

        Assert.Equal(0, result.Exit);
        Assert.Contains("se reemplazaría el perfil que ya existe", result.Out);
        Assert.Contains("Perfiles que se reemplazarían: 1", result.Out);
        Assert.DoesNotContain("reemplazados", result.Out);
        Assert.DoesNotContain("Se reemplazaron", result.Out);
        Assert.Equal(before, Fingerprint(Profiles()));
        Assert.Empty(Directory.GetFiles(Path.Combine(_home.Root, "backups")));
    }

    [Fact]
    public async Task All_y_replace_no_sirven_con_un_paquete_ren4()
    {
        var package = await PackageAsync(ReN4.Host.Tests.Profiles.Plain());

        var result = await _home.RunAsync("import", "ren4", package, "--all");

        Assert.Equal(1, result.Exit);
        Assert.Contains("solo sirven con \"ren4 import streamdock\"", result.Error);
    }

    [Fact]
    public async Task La_ayuda_de_import_explica_all_y_replace()
    {
        var help = await _home.RunAsync("import", "--help");

        Assert.Contains("[--all] [--replace]", help.Out);
        Assert.Contains("backups/importacion-<fecha y hora>.ren4", help.Out);
    }

    // ---- ren4 ---------------------------------------------------------------------------------

    [Fact]
    public async Task Importar_un_paquete_ren4_escribe_el_perfil()
    {
        var package = await PackageAsync(ReN4.Host.Tests.Profiles.Plain());

        var result = await _home.RunAsync("import", "ren4", package);

        Assert.Equal(0, result.Exit);
        Assert.Contains("Perfiles importados: 1", result.Out);
        Assert.Contains("  demo  Demo", result.Out);
        Assert.True(File.Exists(Path.Combine(Profiles(), "demo", "profile.json")));
    }

    [Fact]
    public async Task Un_paquete_con_acciones_sensibles_las_deja_sin_aprobar()
    {
        var package = await PackageAsync(ReN4.Host.Tests.Profiles.WithCommand());

        var result = await _home.RunAsync("import", "ren4", package);

        Assert.Equal(0, result.Exit);
        Assert.Contains("Acciones sensibles sin aprobar: 1", result.Out);
        Assert.Contains("[pendiente]", (await _home.RunAsync("approve", "demo")).Out);
    }

    [Fact]
    public async Task El_simulacro_de_un_paquete_no_escribe_nada_y_no_toca_el_archivo()
    {
        var package = await PackageAsync(ReN4.Host.Tests.Profiles.Plain());
        await _home.RunAsync("users");
        var before = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(package)));

        var result = await _home.RunAsync("import", "ren4", package, "--dry-run");

        Assert.Equal(0, result.Exit);
        Assert.Contains("Simulacro", result.Out);
        Assert.Contains("  demo  Demo", result.Out);
        Assert.Empty(Directory.GetFiles(Profiles(), "*", SearchOption.AllDirectories));
        Assert.Equal(before, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(package))));
    }

    [Fact]
    public async Task Importar_el_mismo_paquete_dos_veces_renombra_el_segundo()
    {
        var package = await PackageAsync(ReN4.Host.Tests.Profiles.Plain());
        await _home.RunAsync("import", "ren4", package);

        var second = await _home.RunAsync("import", "ren4", package);

        Assert.Equal(0, second.Exit);
        Assert.Contains("demo-2", second.Out);
        Assert.Contains("renombrado", second.Out);
    }

    [Fact]
    public async Task Un_archivo_que_no_es_un_paquete_o_no_existe_sale_con_2()
    {
        Directory.CreateDirectory(_source);
        var garbage = Path.Combine(_source, "basura.ren4");
        File.WriteAllText(garbage, "esto no es un zip");

        var bad = await _home.RunAsync("import", "ren4", garbage);
        var missing = await _home.RunAsync("import", "ren4", Path.Combine(_source, "nada.ren4"));

        Assert.Equal(2, bad.Exit);
        Assert.Contains("[ERROR]", bad.Out);
        Assert.Equal(2, missing.Exit);
        Assert.Contains("No existe el archivo", missing.Error);
        Assert.Empty(Directory.Exists(Profiles()) ? Directory.GetDirectories(Profiles()) : []);
    }
}
