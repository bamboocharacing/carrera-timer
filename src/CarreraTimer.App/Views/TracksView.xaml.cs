using System.Windows;
using System.Windows.Controls;

namespace CarreraTimer.App.Views;

public partial class TracksView : UserControl
{
    public TracksView() => InitializeComponent();

    private void OnNew(object sender, RoutedEventArgs e) => NameBox.Focus();
}
