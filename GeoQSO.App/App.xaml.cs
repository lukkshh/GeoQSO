using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using GeoQSO.Core;
using GeoQSO.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace GeoQSO.App;

public partial class App : Application
{
    public static string DisplayVersion { get; } = "GeoQSO " +
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    private ServiceProvider? services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeoQSO");
            var testProfile = Environment.GetEnvironmentVariable("GEOQSO_PROFILE_DIRECTORY");
            if (!string.IsNullOrWhiteSpace(testProfile))
                path = Path.GetFullPath(testProfile);
            Directory.CreateDirectory(path);
            Log.Logger = new LoggerConfiguration().WriteTo.File(Path.Combine(path, "logs", "geoqso-.log"),
                rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14).CreateLogger();
            var preferences = new PreferencesStore(Path.Combine(path, "preferences.json"));
            var initialPreferences = preferences.Read();
            Localization.Apply(initialPreferences.Language);
            GeoTheme.Initialize(initialPreferences.Theme);
            services = new ServiceCollection()
                .AddSingleton(preferences)
                .AddSingleton(TimeProvider.System)
                .AddSingleton<ICallsignLookup, CtyLookup>()
                .AddSingleton<DirectoryLookup>()
                .AddSingleton<IElevationService>(provider => new OpenTopoDataElevationService(
                    new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { MaxResponseContentBufferSize = 65536 },
                    provider.GetRequiredService<TimeProvider>()))
                .AddSingleton(new LogDatabase(Path.Combine(path, "logbook.db")))
                .AddSingleton<ContactSearch>()
                .AddSingleton<LogbookViewModel>().AddSingleton<MainWindow>().BuildServiceProvider();
            await Task.Run(services.GetRequiredService<LogDatabase>().InitializeAsync);
            await services.GetRequiredService<LogbookViewModel>().InitializeAsync();
            MainWindow = services.GetRequiredService<MainWindow>();
            MainWindow.Show();
            GeoTheme.Attach(MainWindow);
        }
        catch (Exception error)
        {
            Log.Error(error, "GeoQSO startup failed");
            LocalizedDialog.Show(DialogKind.StartupError);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        GeoTheme.Detach();
        services?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
