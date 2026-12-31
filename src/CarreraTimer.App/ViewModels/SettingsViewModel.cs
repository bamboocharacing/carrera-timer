using System.Globalization;
using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

/// <summary>Settings are saved as soon as they are changed.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Action _onChanged;

    public SettingsViewModel(AppServices services, Action onChanged)
    {
        _services = services;
        _onChanged = onChanged;
        Controllers =
        [
            .. services.Database.GetControllerColors()
                .Select((color, address) => new ControllerColorRow(address, color, SaveColors)),
        ];
    }

    public IReadOnlyList<CultureInfo> Languages => Localizer.Languages;

    public CultureInfo Language
    {
        get => Localizer.Instance.Culture;
        set
        {
            if (value.Equals(Language))
                return;
            _services.Language = value.Name;
            Localizer.Instance.SetLanguage(value.Name);
            _onChanged();
        }
    }

    public bool ScaleSpeed
    {
        get => _services.ScaleSpeed;
        set => _services.ScaleSpeed = value;
    }

    public bool SimulateTrack
    {
        get => _services.SimulateTrack;
        set
        {
            _services.SimulateTrack = value;
            _onChanged();
        }
    }

    public IReadOnlyList<ControllerColorRow> Controllers { get; }

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    private void SaveColors()
    {
        var colors = Controllers.Select(c => c.Color).ToList();
        if (colors.Distinct().Count() != colors.Count)
        {
            Message = Localizer.Instance["Error_ColorsNotUnique"];
            return;
        }

        _services.Database.SaveControllerColors(colors);
        Message = Localizer.Instance["Saved"];
    }
}

public sealed partial class ControllerColorRow(int address, ControllerColor color, Action onChanged) : ObservableObject
{
    public string Name { get; } = Localizer.Instance.Format("ControllerNumber", address + 1);

    public IReadOnlyList<ControllerColor> Colors { get; } = Enum.GetValues<ControllerColor>();

    [ObservableProperty]
    public partial ControllerColor Color { get; set; } = color;

    partial void OnColorChanged(ControllerColor value) => onChanged();
}
