using System.ComponentModel;
using System.Windows;
using wim_updater.ViewModels;

namespace wim_updater;

public partial class MainWindow
{
    private readonly MainViewModel _viewModel;
    private bool _closeWhenFinished;

    public MainWindow(MainViewModel viewModel)
    {
        DataContext = _viewModel = viewModel;
        InitializeComponent();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Screen) &&
                viewModel.Screen == ViewModels.Screen.Finished && _closeWhenFinished)
            {
                Close();
            }
        };
    }

    // Closing mid-run would leave the image mounted, so cancel first and close once it's unmounted.
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_viewModel.IsCleaningLeftovers)
        {
            e.Cancel = true;
            return;
        }

        if (_viewModel.Screen != ViewModels.Screen.Running)
        {
            return;
        }

        e.Cancel = true;
        if (_closeWhenFinished)
        {
            return;
        }

        var answer = MessageBox.Show(this,
            "An update is running. Cancel it and close? The app will close once the image is safely unmounted.",
            "WIM Updater", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        if (_viewModel.Screen != ViewModels.Screen.Running)
        {
            // It finished while the question was open.
            Dispatcher.BeginInvoke(Close);
            return;
        }

        _closeWhenFinished = true;
        if (_viewModel.CancelCommand.CanExecute(null))
        {
            _viewModel.CancelCommand.Execute(null);
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
