using System.Windows;
using System.Windows.Controls;

namespace CarreraTimer.App.Views;

public partial class PlayersView : UserControl
{
    public PlayersView() => InitializeComponent();

    private void OnNew(object sender, RoutedEventArgs e) => NameBox.Focus();
}
