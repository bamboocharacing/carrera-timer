using CarreraTimer.App.Localization;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

public sealed partial class PlayersViewModel : EditListViewModel<Player>
{
    private const int MaximumShortName = 4;
    private readonly Database _database;

    public PlayersViewModel(Database database)
    {
        _database = database;
        Initialize();
    }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string ShortName { get; set; } = "";

    protected override IReadOnlyList<Player> LoadItems() => _database.GetPlayers();

    protected override void ShowItem(Player? item)
    {
        Name = item?.Name ?? "";
        ShortName = item?.ShortName ?? "";
    }

    protected override (Player? Item, string? Error) ReadForm()
    {
        var name = Name.Trim();
        var shortName = ShortName.Trim();
        if (name.Length == 0)
            return (null, "Error_NameRequired");
        if (shortName.Length is 0 or > MaximumShortName)
            return (null, "Error_ShortNameRequired");
        return ((Selected ?? new Player(0, "", "")) with { Name = name, ShortName = shortName }, null);
    }

    protected override Player SaveItem(Player item) => _database.SavePlayer(item);

    protected override void DeleteItem(Player item) => _database.DeletePlayer(item.Id);

    protected override string GetDeleteQuestion(Player item) => Localizer.Instance.Format("Confirm_Delete", item.Name);

    protected override bool IsSame(Player first, Player second) => first.Id == second.Id;
}
