using System.Windows;
using System.Windows.Controls;

namespace CarreraTimer.App.Views;

public partial class CarsView : UserControl
{
    public CarsView() => InitializeComponent();

    private void OnNew(object sender, RoutedEventArgs e) => NameBox.Focus();
}
