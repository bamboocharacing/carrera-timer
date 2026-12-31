using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

/// <summary>A player with car, controller and car settings for the next session.</summary>
public sealed partial class ParticipantViewModel : ObservableObject
{
    private readonly Database _database;
    private Car _car;

    /// <param name="cars">The default car followed by all others.</param>
    public ParticipantViewModel(
        Database database, Player player, IReadOnlyList<Car> cars, IReadOnlyList<ControllerColor> colors)
    {
        _database = database;
        Player = player;
        Cars = cars;
        Colors = colors;
        Color = player.LastColor is { } color && colors.Contains(color) ? color : null;
        _car = FindCar(player.LastCarId);
        LoadSettings();
    }

    [ObservableProperty]
    public partial Player Player { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<Car> Cars { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ControllerColor> Colors { get; private set; }

    public Car Car
    {
        get => _car;
        set
        {
            // The combo box sets null while its list is replaced.
            if (value is null || !SetProperty(ref _car, value))
                return;
            LoadSettings();
        }
    }

    [ObservableProperty]
    public partial ControllerColor? Color { get; set; }

    [ObservableProperty]
    public partial int Speed { get; set; }

    [ObservableProperty]
    public partial int Brake { get; set; }

    [ObservableProperty]
    public partial int Fuel { get; set; }

    /// <summary>Applies changes from other pages. Settings that are not saved yet are kept.</summary>
    public void Update(Player player, IReadOnlyList<Car> cars, IReadOnlyList<ControllerColor> colors)
    {
        var (carId, color) = (_car.Id, Color);
        Player = player;
        Cars = cars;
        Colors = colors;
        Color = color is { } value && colors.Contains(value) ? value : null;

        _car = FindCar(carId);
        OnPropertyChanged(nameof(Car));
        if (_car.Id != carId)
            LoadSettings();
    }

    private Car FindCar(long? id) => Cars.FirstOrDefault(c => c.Id == id) ?? Cars[0];

    private void LoadSettings()
    {
        var settings = _database.GetCarSettings(Player.Id, _car.Id);
        (Speed, Brake, Fuel) = (settings.Speed, settings.Brake, settings.Fuel);
    }
}
