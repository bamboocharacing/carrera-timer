using System.Windows;
using System.Windows.Controls;

namespace CarreraTimer.App.Views;

/// <summary>The toolbar of the pages that edit a list of items.</summary>
public partial class EditToolbar : UserControl
{
    public EditToolbar() => InitializeComponent();

    /// <summary>Raised before the form is cleared for a new item.</summary>
    public event RoutedEventHandler? NewClick;

    private void OnNew(object sender, RoutedEventArgs e) => NewClick?.Invoke(this, e);
}
