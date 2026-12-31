using System.Globalization;
using CarreraTimer.App.Localization;
using CarreraTimer.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CarreraTimer.App.ViewModels;

public sealed partial class TracksViewModel : EditListViewModel<Track>
{
    private readonly Database _database;

    public TracksViewModel(Database database)
    {
        _database = database;
        Initialize();
    }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Length { get; set; } = "";

    [ObservableProperty]
    public partial string CheckLane1 { get; set; } = "";

    [ObservableProperty]
    public partial string CheckLane2 { get; set; } = "";

    protected override IReadOnlyList<Track> LoadItems() => _database.GetTracks();

    protected override void ShowItem(Track? item)
    {
        Name = item?.Name ?? "";
        Length = FormatNumber(item?.Length);
        CheckLane1 = FormatNumber(item?.CheckLane1);
        CheckLane2 = FormatNumber(item?.CheckLane2);
    }

    protected override (Track? Item, string? Error) ReadForm()
    {
        var name = Name.Trim();
        if (name.Length == 0)
            return (null, "Error_NameRequired");
        if (!TryParseNumber(Length, out var length) || length is not > 0)
            return (null, "Error_TrackLength");
        if (!TryParseNumber(CheckLane1, out var first) || !TryParseNumber(CheckLane2, out var second)
            || first <= 0 || first >= length || second <= first || second >= length
            || (second is not null && first is null))
        {
            return (null, "Error_CheckLanes");
        }

        return (new Track(Selected?.Id ?? 0, name, length.Value, first, second), null);
    }

    protected override Track SaveItem(Track item) => _database.SaveTrack(item);

    protected override void DeleteItem(Track item) => _database.DeleteTrack(item.Id);

    protected override string GetDeleteQuestion(Track item) =>
        Localizer.Instance.Format("Confirm_DeleteTrack", item.Name);

    protected override bool IsSame(Track first, Track second) => first.Id == second.Id;

    private static string FormatNumber(double? number) => number?.ToString("0.###", Localizer.Instance.Culture) ?? "";

    /// <summary>Accepts a comma or a point as decimal separator. An empty text is null.</summary>
    private static bool TryParseNumber(string text, out double? number)
    {
        number = null;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        if (!double.TryParse(
                text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            return false;
        number = value;
        return true;
    }
}
