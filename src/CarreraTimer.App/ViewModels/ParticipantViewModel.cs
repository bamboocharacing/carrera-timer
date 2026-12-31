using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

/// <summary>A player with car, controller and car settings for the next session.</summary>
public sealed partial class ParticipantViewModel : ObservableObject
{
    private readonly Database _database;

    public ParticipantViewModel(
        Database database, Player player, IReadOnlyList<Car> cars, IReadOnlyList<ControllerColor> colors)
    {
        _database = database;
        Player = player;
        Cars = cars;
        Colors = colors;
        Color = player.LastColor is { } color && colors.Contains(color) ? color : null;
        Car = cars.FirstOrDefault(c => c.Id == player.LastCarId);
    }

    [ObservableProperty]
    public partial Player Player { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<Car> Cars { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ControllerColor> Colors { get; private set; }

    [ObservableProperty]
    public partial Car? Car { get; set; }

    [ObservableProperty]
    public partial ControllerColor? Color { get; set; }

    [ObservableProperty]
    public partial int Speed { get; set; } = CarSettings.Default.Speed;

    [ObservableProperty]
    public partial int Brake { get; set; } = CarSettings.Default.Brake;

    [ObservableProperty]
    public partial int Fuel { get; set; } = CarSettings.Default.Fuel;

    public void Update(Player player, IReadOnlyList<Car> cars, IReadOnlyList<ControllerColor> colors)
    {
        var (carId, color) = (Car?.Id, Color);
        Player = player;
        Cars = cars;
        Colors = colors;
        Car = cars.FirstOrDefault(c => c.Id == carId);
        Color = color is { } value && colors.Contains(value) ? value : null;
    }

    partial void OnCarChanged(Car? oldValue, Car? newValue)
    {
        if (newValue is null || newValue.Id == oldValue?.Id)
            return;

        var settings = _database.GetCarSettings(Player.Id, newValue.Id);
        (Speed, Brake, Fuel) = (settings.Speed, settings.Brake, settings.Fuel);
    }
}
