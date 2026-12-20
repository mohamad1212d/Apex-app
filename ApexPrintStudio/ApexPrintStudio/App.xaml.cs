using System.Windows;
using System.Windows.Threading;
using ApexPrintStudio.Services;
using ApexPrintStudio.ViewModels;
using ApexPrintStudio.Views;

namespace ApexPrintStudio;

public partial class App : Application
{
    private MainViewModel? _mainViewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var themeService = new ThemeService();
        _mainViewModel = new MainViewModel(themeService);

        var mainWindow = new MainWindow(_mainViewModel, themeService);
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mainViewModel?.Dispose();
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"An unexpected error occurred:\n\n{e.Exception.Message}",
            "Apex Print Studio",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
