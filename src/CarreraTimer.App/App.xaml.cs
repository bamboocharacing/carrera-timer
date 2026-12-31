using System.IO;
using System.Windows;
using System.Windows.Threading;
using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.App.ViewModels;
using CarreraTimer.App.Views;

namespace CarreraTimer.App;

public partial class App : Application
{
    private AppServices? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
        Localizer.Instance.SetLanguage(null);

        // --data <folder> keeps separate data, for example for tests.
        // --simulate uses the simulated track for this run, without changing the setting.
        var dataIndex = Array.IndexOf(e.Args, "--data") + 1;
        var dataFolder = dataIndex > 0 && dataIndex < e.Args.Length
            ? Path.GetFullPath(e.Args[dataIndex])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CarreraTimer");
        try
        {
            _services = new AppServices(dataFolder, e.Args.Contains("--simulate"));
        }
        catch (Exception ex)
        {
            Dialogs.ShowError(Localizer.Instance.Format("Error_Unexpected", ex.Message));
            Shutdown(1);
            return;
        }

        Localizer.Instance.SetLanguage(_services.Language);
        MainWindow = new MainWindow { DataContext = new MainViewModel(_services) };
        MainWindow.Show();
        _services.Connection.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // The connection loop does not need the UI thread, so waiting here is safe.
        if (_services is { } services)
            Task.Run(async () => await services.DisposeAsync()).Wait(TimeSpan.FromSeconds(5));
        base.OnExit(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Dialogs.ShowError(Localizer.Instance.Format("Error_Unexpected", e.Exception.Message));
        e.Handled = true;
    }
}
