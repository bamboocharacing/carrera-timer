using CarreraTimer.App.Localization;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

public sealed partial class CarsViewModel : EditListViewModel<Car>
{
    private const int DefaultScale = 32;
    private readonly Database _database;

    public CarsViewModel(Database database)
    {
        _database = database;
        Initialize();
    }

    public IReadOnlyList<int> Scales { get; } = [32, 24];

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial int Scale { get; set; } = DefaultScale;

    protected override IReadOnlyList<Car> LoadItems() => _database.GetCars();

    protected override void ShowItem(Car? item)
    {
        Name = item?.Name ?? "";
        Scale = item?.Scale ?? DefaultScale;
    }

    protected override (Car? Item, string? Error) ReadForm()
    {
        var name = Name.Trim();
        return name.Length == 0
            ? (null, "Error_NameRequired")
            : (new Car(Selected?.Id ?? 0, name, Scale), null);
    }

    protected override Car SaveItem(Car item) => _database.SaveCar(item);

    protected override void DeleteItem(Car item) => _database.DeleteCar(item.Id);

    protected override string GetDeleteQuestion(Car item) => Localizer.Instance.Format("Confirm_Delete", item.Name);

    protected override bool IsSame(Car first, Car second) => first.Id == second.Id;
}
