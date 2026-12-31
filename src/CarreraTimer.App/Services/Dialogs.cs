using System.Windows;

namespace CarreraTimer.App.Services;

internal static class Dialogs
{
    private const string Title = "Carrera Timer";

    public static bool Confirm(string text) =>
        MessageBox.Show(text, Title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public static void ShowError(string text) =>
        MessageBox.Show(text, Title, MessageBoxButton.OK, MessageBoxImage.Error);
}
