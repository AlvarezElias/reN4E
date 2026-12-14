using ReN4.Host.Profiles;
using ReN4.Storage;

namespace ReN4.Host.Tests;

public class ImportBackupTests
{
    [Fact]
    public async Task Un_respaldo_cancelado_responde_con_un_error_y_no_deja_ningun_ren4()
    {
        var root = Path.Combine(Path.GetTempPath(), "ren4-backup-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var profiles = Path.Combine(root, "profiles");
            Directory.CreateDirectory(Path.Combine(profiles, "demo"));
            File.WriteAllText(Path.Combine(profiles, "demo", "profile.json"), Profiles.Plain());
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();

            var (path, error) = await ImportBackup.WriteAsync(
                new ReN4.Core.Storage.DiskProfileFileStore(profiles), ["demo"], Path.Combine(root, "backups"), "0.0.0", DateTimeOffset.UtcNow, cancelled.Token);

            Assert.Null(path);
            Assert.Contains("canceló", error);
            Assert.Empty(Directory.Exists(Path.Combine(root, "backups")) ? Directory.GetFiles(Path.Combine(root, "backups")) : []);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Un_respaldo_normal_se_guarda_con_permisos_privados_y_nombre_con_fecha()
    {
        var root = Path.Combine(Path.GetTempPath(), "ren4-backup-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var profiles = Path.Combine(root, "profiles");
            Directory.CreateDirectory(Path.Combine(profiles, "demo"));
            File.WriteAllText(Path.Combine(profiles, "demo", "profile.json"), Profiles.Plain());

            var (path, error) = await ImportBackup.WriteAsync(
                new ReN4.Core.Storage.DiskProfileFileStore(profiles), ["demo"], Path.Combine(root, "backups"), "0.0.0", DateTimeOffset.UtcNow, CancellationToken.None);

            Assert.Null(error);
            Assert.Matches(@"^backups/importacion-\d{4}-\d{2}-\d{2}-\d{6}\.ren4$", path);
            var file = Path.Combine(root, path!);
            Assert.True(new FileInfo(file).Length > 0);
            if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
