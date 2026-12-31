using System.Windows;
using System.Windows.Input;

namespace CarreraTimer.App.Views;

public partial class MainWindow : Window
{
    private bool _isFullScreen;

    public MainWindow()
    {
        InitializeComponent();
        SetFullScreen(true);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F11 || (e.Key == Key.Escape && _isFullScreen))
        {
            SetFullScreen(!_isFullScreen);
            e.Handled = true;
        }
        else if (Hotkey.Process(this, e))
        {
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnToggleFullScreen(object sender, RoutedEventArgs e) => SetFullScreen(!_isFullScreen);

    private void OnExit(object sender, RoutedEventArgs e) => Close();

    private void SetFullScreen(bool isFullScreen)
    {
        _isFullScreen = isFullScreen;

        // A maximized window only covers the taskbar if the border is removed before maximizing.
        WindowState = WindowState.Normal;
        WindowStyle = isFullScreen ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = isFullScreen ? ResizeMode.NoResize : ResizeMode.CanResize;
        if (isFullScreen)
            WindowState = WindowState.Maximized;
    }
}
