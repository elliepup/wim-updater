using System.Windows;
using System.Windows.Input;

namespace wim_updater.Views.UserControls;

/// <summary>
/// Interaction logic for Header.xaml
/// </summary>
public partial class Header
{
    public Header()
    {
        InitializeComponent();
    }

    private void Border_MouseLeftButtonDown(object _, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            Window.GetWindow(this)?.DragMove();
        }
    }

    private void MinimizeButton_Click(object _1, RoutedEventArgs _2)
    {
        Window.GetWindow(this)!.WindowState = WindowState.Minimized;
    }

    private void ExitButton_Click(object _1, RoutedEventArgs _2)
    {
        Application.Current.Shutdown();
    }
}
