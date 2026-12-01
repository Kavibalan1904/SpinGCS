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
            Log.Error(args.Exception, "WPF DispatcherUnhandledException");
            args.Handled = true;
            try
            {
                MessageBox.Show(
                    $"An unexpected error occurred:\n\n{args.Exception.Message}",
                    "Spin GCS - Application Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch
            {
                // Fallback if dialog cannot be shown
            }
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

        SplashScreenWindow? splash = null;
        try
        {
            splash = new SplashScreenWindow();
            splash.Show();
            splash.UpdateStatus("Initializing Core Host & Diagnostics...", 10);

            string dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "spingcs.db");
            Log.Information("Using SQLite database at {DbPath}", dbPath);

            await Task.Run(async () =>
            {
                splash.UpdateStatus("Configuring services & metrology database...", 25);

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
                        services.AddSingleton<IPartScreenLayoutService, PartScreenLayoutService>();
                        services.AddSingleton<IUserPreferencesService, UserPreferencesService>();
                        services.AddScoped<IMeasurementService, MeasurementService>();
                        services.AddScoped<ISpcAnalysisService, SpcAnalysisService>();
                        services.AddScoped<IReportService, ReportService>();
                        services.AddScoped<IDatabaseBackupService, SqliteBackupService>();

                        // ViewModels
                        services.AddSingleton<ShellViewModel>();
                        services.AddTransient<DimensionEditorViewModel>();
                        services.AddSingleton<MeasureViewModel>();
                        services.AddSingleton<VisualGaugeViewModel>();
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

                splash.UpdateStatus("Starting application host...", 45);
                await _host.StartAsync();

                splash.UpdateStatus("Verifying database schema & default configuration...", 60);
                // Ensure database is initialized with default admin and simulator device
                using (var scope = _host.Services.CreateScope())
                {
                    var db = scope.ServiceProvider.GetRequiredService<SpinGcsDbContext>();
                    await DatabaseInitializer.InitializeAsync(db);

                    splash.UpdateStatus("Initializing acquisition engine & probe drivers...", 75);
                    // Start real-time acquisition engine across all enabled devices and channels
                    var acq = _host.Services.GetRequiredService<IAcquisitionEngine>();
                    var devices = await db.Devices.Where(d => d.Enabled).ToListAsync();
                    var channels = await db.Channels.ToListAsync();
                    var calibrations = await db.Calibrations.Where(c => c.IsActive).ToListAsync();
                    if (devices.Count > 0 && channels.Count > 0)
                    {
                        await acq.StartAsync(devices, channels, calibrations);
                        Log.Information("Acquisition engine started successfully with {ChannelCount} channels across {DeviceCount} devices.",
                            channels.Count, devices.Count);
                    }
                }
            });

            splash.UpdateStatus("Loading main workspace & measurement layout...", 90);
            var mainWindow = _host!.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnMainWindowClose;

            splash.UpdateStatus("Ready.", 100);
            await Task.Delay(350); // Smooth visual finish so user sees 100% completion

            mainWindow.Show();
            await splash.FadeOutAndCloseAsync();
            Log.Information("Spin GCS MainWindow displayed successfully.");
        }
        catch (Exception ex)
        {
            splash?.Close();
            Log.Fatal(ex, "Unhandled fatal exception during application startup");
            MessageBox.Show($"Failed to start Spin GCS:\n\n{ex.Message}\n\nCheck log at: {Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs")}", "Spin GCS Startup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host != null)
        {
            try
            {
                using var scope = _host.Services.CreateScope();
                var measService = scope.ServiceProvider.GetService<IMeasurementService>();
                var sessionService = scope.ServiceProvider.GetService<IAppSessionService>();
                if (measService != null)
                {
                    var activeBatch = await measService.GetActiveBatchAsync();
                    if (activeBatch != null)
                    {
                        await measService.EndBatchAsync(activeBatch.Id, sessionService?.CurrentUser?.Id ?? 1);
                    }
                }

                var prefsService = scope.ServiceProvider.GetService<IUserPreferencesService>();
                var backupService = scope.ServiceProvider.GetService<IDatabaseBackupService>();
                if (prefsService?.Current.AutoBackupOnExit == true && backupService != null)
                {
                    string backupDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Backups");
                    await backupService.BackupDatabaseAsync(backupDir);
                }
            }
            catch { }

            var acq = _host.Services.GetService<IAcquisitionEngine>();
            if (acq != null)
            {
                try { await acq.StopAsync(); } catch { }
            }
            await _host.StopAsync();
            _host.Dispose();
        }

        Log.Information("Spin GCS Application Exited cleanly.");
        Log.CloseAndFlush();

        base.OnExit(e);
    }
}
