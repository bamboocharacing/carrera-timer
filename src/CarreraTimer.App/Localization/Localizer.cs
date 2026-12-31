using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;

namespace CarreraTimer.App.Localization;

/// <summary>
/// Provides texts in the selected language. To add a language, add a Strings.{code}.resx file and its code here.
/// </summary>
public sealed class Localizer : INotifyPropertyChanged
{
    private readonly ResourceManager _texts = new("CarreraTimer.App.Resources.Strings", typeof(Localizer).Assembly);

    private Localizer()
    {
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    // Must be initialized before Instance, which uses it.
    public static IReadOnlyList<CultureInfo> Languages { get; } = [new("en"), new("de")];

    public static Localizer Instance { get; } = new();

    public CultureInfo Culture { get; private set; } = Languages[0];

    public string this[string key] => _texts.GetString(key, Culture) ?? key;

    /// <summary>Selects a language, or the one Windows uses if the code is null.</summary>
    public void SetLanguage(string? code)
    {
        code ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        Culture = Languages.FirstOrDefault(l => l.Name == code) ?? Languages[0];
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(Binding.IndexerName));
    }

    public string Format(string key, params object[] values) => string.Format(Culture, this[key], values);
}
