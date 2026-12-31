using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using CarreraTimer.App.Localization;

namespace CarreraTimer.App;

/// <summary>
/// Gives a button a hotkey and shows it on the button: app:Hotkey.Gesture="Shift+F9".
/// Only visible and enabled buttons react, so different pages can use the same keys.
/// </summary>
public static class Hotkey
{
    public static readonly DependencyProperty GestureProperty = DependencyProperty.RegisterAttached(
        "Gesture", typeof(string), typeof(Hotkey), new PropertyMetadata(null, OnGestureChanged));

    private static readonly DependencyPropertyKey LabelPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "Label", typeof(string), typeof(Hotkey), new PropertyMetadata(null));

    public static readonly DependencyProperty LabelProperty = LabelPropertyKey.DependencyProperty;

    public static string? GetGesture(Button button) => (string?)button.GetValue(GestureProperty);

    public static void SetGesture(Button button, string? value) => button.SetValue(GestureProperty, value);

    /// <summary>The gesture with localized names of the modifier keys.</summary>
    public static string? GetLabel(DependencyObject button) => (string?)button.GetValue(LabelProperty);

    /// <summary>Clicks the button that has the pressed key as its hotkey.</summary>
    /// <returns>Whether there is such a button.</returns>
    public static bool Process(DependencyObject root, KeyEventArgs e)
    {
        var gesture = GetPressedGesture(e);
        if (gesture is null || FindButton(root, gesture) is not { } button)
            return false;

        // Holding a key must not start and pause a race repeatedly.
        if (!e.IsRepeat)
            Click(button);
        return true;
    }

    private static void OnGestureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var button = (Button)d;
        var label = (e.NewValue as string)?
            .Replace("Ctrl", Localizer.Instance["Key_Ctrl"])
            .Replace("Shift", Localizer.Instance["Key_Shift"]);
        button.SetValue(LabelPropertyKey, label);
        AutomationProperties.SetAcceleratorKey(button, label ?? "");
        button.SetResourceReference(ContentControl.ContentTemplateProperty, "HotkeyContent");
    }

    private static string? GetPressedGesture(KeyEventArgs e)
    {
        // Windows reports keys pressed together with Alt, and F10, as system keys.
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var name = key switch
        {
            >= Key.F1 and <= Key.F12 => key.ToString(),
            >= Key.D1 and <= Key.D9 => (key - Key.D0).ToString(CultureInfo.InvariantCulture),
            >= Key.NumPad1 and <= Key.NumPad9 => (key - Key.NumPad0).ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
        if (name is null)
            return null;

        return Keyboard.Modifiers switch
        {
            ModifierKeys.None => name,
            ModifierKeys.Control => "Ctrl+" + name,
            ModifierKeys.Shift => "Shift+" + name,
            ModifierKeys.Alt => "Alt+" + name,
            _ => null,
        };
    }

    private static Button? FindButton(DependencyObject element, string gesture)
    {
        if (element is UIElement { IsVisible: false })
            return null;
        if (element is Button { IsEnabled: true } button && GetGesture(button) == gesture)
            return button;

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            if (FindButton(VisualTreeHelper.GetChild(element, i), gesture) is { } found)
                return found;
        }

        return null;
    }

    private static void Click(Button button)
    {
        // Same order as a real click: first the event, then the command.
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, button));
        if (button.Command is { } command && command.CanExecute(button.CommandParameter))
            command.Execute(button.CommandParameter);
    }
}

/// <summary>Converts the index of a list item to the gesture "{parameter}{number}" for the first 9 items.</summary>
public sealed class IndexGestureConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int index and < 9 ? $"{parameter}{index + 1}" : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Makes the hotkey slightly smaller than the text of its button.</summary>
public sealed class HotkeyFontSizeConverter : IValueConverter
{
    private const double Factor = 0.8;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double size ? size * Factor : DependencyProperty.UnsetValue;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
