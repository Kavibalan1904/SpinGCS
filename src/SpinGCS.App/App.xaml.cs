using System.IO;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using SpinGCS.App.ViewModels;
using SpinGCS.App.ViewModels.Pages;
using SpinGCS.App.Views;
using SpinGCS.Application.Acquisition;
using SpinGCS.Application.Calibrations;
using SpinGCS.Application.Common.Interfaces;
using SpinGCS.Application.Devices;
using SpinGCS.Application.Measurements;
using SpinGCS.Application.Parts;
using SpinGCS.Application.Audit;
using SpinGCS.Application.Reports;
using SpinGCS.Application.Security;
using SpinGCS.Application.Services;
using SpinGCS.Application.Spc;
using SpinGCS.Infrastructure.Drivers;
using SpinGCS.Infrastructure.Export;
using SpinGCS.Infrastructure.Logging;
using SpinGCS.Infrastructure.Persistence;
using SpinGCS.Infrastructure.Repositories;
using SpinGCS.Infrastructure.Security;

namespace SpinGCS.App;

public partial class App : System.Windows.Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Log.Logger = SerilogConfiguration.CreateLogger(AppDomain.CurrentDomain.BaseDirectory);
        Log.Information("Starting Spin GCS Application...");

        DispatcherUnhandledException += (s, args) =>
        {
            Log.Fatal(args.Exception, "WPF DispatcherUnhandledException");
            Log.CloseAndFlush();
        };

        AppDomain.CurrentDomain.UnhandledException += (s, args) =>
        {
            Log.Fatal(args.ExceptionObject as Exception, "AppDomain UnhandledException");
            Log.CloseAndFlush();
        };

        TaskScheduler.UnobservedTaskException += (s, args) =>
        {
            Log.Fatal(args.Exception, "TaskScheduler UnobservedTaskException");
            Log.CloseAndFlush();
        };

        // Crucial for async OnStartup in WPF: Prevent premature shutdown before MainWindow is displayed
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        try
        {
            string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spingcs.db");
            Log.Information("Using SQLite database at {DbPath}", dbPath);

            _host = Host.CreateDefaultBuilder()
                .UseSerilog()
                .ConfigureServices((_, services) =>
                {
                    // Persistence
                    services.AddDbContext<SpinGcsDbContext>(options =>
                        options.UseSqlite($"Data Source={dbPath}"));
                    services.AddScoped<IUnitOfWork, UnitOfWork>();

                    // Driver Factory & Acquisition
                    services.AddSingleton<IProbeDriverFactory, ProbeDriverFactory>();
                    services.AddSingleton<IAcquisitionEngine, AcquisitionEngine>();

                    // Core Application Services
                    services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
                    services.AddSingleton<IAppSessionService, AppSessionService>();
                    services.AddScoped<IAuthService, AuthService>();
                    services.AddScoped<IAuditService, AuditService>();
                    services.AddScoped<ICalibrationService, CalibrationService>();
                    services.AddScoped<IDeviceManagementService, DeviceManagementService>();
                    services.AddScoped<IPartService, PartService>();
                    services.AddScoped<IMeasurementService, MeasurementService>();
                    services.AddScoped<ISpcAnalysisService, SpcAnalysisService>();
                    services.AddScoped<IReportService, ReportService>();
                    services.AddScoped<IDatabaseBackupService, SqliteBackupService>();

                    // ViewModels
                    services.AddSingleton<ShellViewModel>();
                    services.AddTransient<MeasureViewModel>();
                    services.AddTransient<ChartsViewModel>();
                    services.AddTransient<PartsViewModel>();
                    services.AddTransient<CalibrationViewModel>();
                    services.AddTransient<DevicesViewModel>();
                    services.AddSingleton<ReportsViewModel>();
                    services.AddSingleton<AuditViewModel>();
                    services.AddSingleton<SettingsViewModel>();

                    // Views
                    services.AddSingleton<MainWindow>();
                })
                .Build();

            await _host.StartAsync();

            // Ensure database is initialized with default admin and simulator device
            using (var scope = _host.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<SpinGcsDbContext>();
                await DatabaseInitializer.InitializeAsync(db);
            }

            var mainWindow = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            mainWindow.Show();
            Log.Information("Spin GCS MainWindow displayed successfully.");
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Unhandled fatal exception during application startup");
            MessageBox.Show($"Failed to start Spin GCS:\n\n{ex.Message}\n\nCheck log at: {Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs")}", "Spin GCS Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host != null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        Log.Information("Spin GCS Application Exited cleanly.");
        Log.CloseAndFlush();

        base.OnExit(e);
    }
}
