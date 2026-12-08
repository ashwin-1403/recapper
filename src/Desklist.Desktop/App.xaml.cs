using System.Windows;
using System.Windows.Threading;
using Desklist.Core;
using Desklist.Core.Storage;
using Desklist.Desktop.Services;
using Desklist.Desktop.ViewModels;

namespace Desklist.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        // Same database as the web app, so sessions recorded here show up there too.
        var store = new DesklistStore(AppPaths.DatabasePath);
        var window = new MainWindow(new MainViewModel(store, new DialogService()));
        MainWindow = window;
        window.Show();
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "Recapper — unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
