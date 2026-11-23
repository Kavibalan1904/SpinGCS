using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using SpinGCS.App.ViewModels;
using SpinGCS.App.ViewModels.Pages;
using SpinGCS.App.Views;
using SpinGCS.Application.Services;
using SpinGCS.Infrastructure.Logging;

namespace SpinGCS.App;

public partial class App : System.Windows.Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Log.Logger = SerilogConfiguration.CreateLogger(AppDomain.CurrentDomain.BaseDirectory);
        Log.Information("Starting Spin GCS Application...");

        _host = Host.CreateDefaultBuilder()
            .UseSerilog()
            .ConfigureServices((_, services) =>
            {
                // Core Application Services
                services.AddSingleton<IAppSessionService, AppSessionService>();

                // ViewModels
                services.AddSingleton<ShellViewModel>();
                services.AddSingleton<MeasureViewModel>();
                services.AddSingleton<ChartsViewModel>();
                services.AddSingleton<PartsViewModel>();
                services.AddSingleton<CalibrationViewModel>();
                services.AddSingleton<DevicesViewModel>();
                services.AddSingleton<ReportsViewModel>();
                services.AddSingleton<AuditViewModel>();
                services.AddSingleton<SettingsViewModel>();

                // Views
                services.AddSingleton<MainWindow>();
            })
            .Build();

        await _host.StartAsync();

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.Show();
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
