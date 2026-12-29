using System.IO;
using System.Windows;
using wim_updater.Services;
using wim_updater.ViewModels;

namespace wim_updater;

public partial class App : Application
{
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A second instance would mistake the first one's live mount for a leftover.
        _instance = new Mutex(true, @"Global\WimUpdater", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("WIM Updater is already running on this computer.", "WIM Updater");
            Shutdown();
            return;
        }

        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WimUpdater");
        new MainWindow(new MainViewModel(new DismImageServicing(), new UpdateCatalog(), dataDirectory)).Show();
    }
}
