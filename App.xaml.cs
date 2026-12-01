using System.IO;
using System.Windows;
using Gastubis.Data;
using Gastubis.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Gastubis;

public partial class App : Application
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Gastubis");

    public static string DatabasePath => Path.Combine(DataDirectory, "gastubis.db");

    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            Directory.CreateDirectory(DataDirectory);

            // Keep WebView2 cache inside %LocalAppData%\Gastubis\WebView2 so installed builds in Program Files never fail
            var webView2Dir = Path.Combine(DataDirectory, "WebView2");
            Directory.CreateDirectory(webView2Dir);
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", webView2Dir);

            MigrateLegacyDatabaseIfNeeded();

            var services = new ServiceCollection();
            services.AddWpfBlazorWebView();

            services.AddDbContextFactory<GastubisDbContext>(options =>
                options.UseSqlite($"Data Source={DatabasePath}"));

            services.AddScoped<GastubisService>();

            _serviceProvider = services.BuildServiceProvider();

            using (var scope = _serviceProvider.CreateScope())
            {
                var gastubisService = scope.ServiceProvider.GetRequiredService<GastubisService>();
                gastubisService.EnsureInitializedAsync().GetAwaiter().GetResult();
            }

            var mainWindow = new MainWindow(_serviceProvider);
            MainWindow = mainWindow;
            mainWindow.Show();
        }
        catch (Exception ex)
        {
            try
            {
                Directory.CreateDirectory(DataDirectory);
                File.WriteAllText(Path.Combine(DataDirectory, "startup-error.log"), ex.ToString());
            }
            catch { }

            MessageBox.Show(
                $"No se pudo iniciar Gastubis:\n\n{ex.Message}",
                "Gastubis — Error de inicio",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private static void MigrateLegacyDatabaseIfNeeded()
    {
        if (File.Exists(DatabasePath)) return;

        var candidateLegacyDirs = new[]
        {
            AppContext.BaseDirectory,
            @"C:\Antigravity\Gastubis"
        };

        foreach (var dir in candidateLegacyDirs)
        {
            var legacyDb = Path.Combine(dir, "gastubis.db");
            if (File.Exists(legacyDb))
            {
                foreach (var suffix in new[] { "", "-wal", "-shm" })
                {
                    var src = legacyDb + suffix;
                    var dst = DatabasePath + suffix;
                    if (File.Exists(src) && !File.Exists(dst))
                    {
                        File.Copy(src, dst, overwrite: false);
                    }
                }
                break;
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}
