using System.Collections.ObjectModel;
using CarreraTimer.App.Localization;
using CarreraTimer.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CarreraTimer.App.ViewModels;

/// <summary>Base of the pages that show a list of items with a form to edit the selected one.</summary>
public abstract partial class EditListViewModel<T> : ObservableObject
    where T : class
{
    public ObservableCollection<T> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial T? Selected { get; set; }

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    protected abstract IReadOnlyList<T> LoadItems();

    /// <summary>Fills the form with an item, or clears it for a new one.</summary>
    protected abstract void ShowItem(T? item);

    /// <summary>Creates an item from the form, or returns the text key of an error.</summary>
    protected abstract (T? Item, string? Error) ReadForm();

    protected abstract T SaveItem(T item);

    protected abstract void DeleteItem(T item);

    protected abstract string GetDeleteQuestion(T item);

    protected abstract bool IsSame(T first, T second);

    protected void Initialize()
    {
        Reload(null);
        ShowItem(Selected);
    }

    partial void OnSelectedChanged(T? value)
    {
        Message = "";
        ShowItem(value);
    }

    [RelayCommand]
    private void New()
    {
        Selected = null;
        Message = "";
        ShowItem(null);
    }

    [RelayCommand]
    private void Save()
    {
        var (item, error) = ReadForm();
        if (item is null)
        {
            Message = Localizer.Instance[error!];
            return;
        }

        Reload(SaveItem(item));
        Message = Localizer.Instance["Saved"];
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        if (Selected is not { } item || !Dialogs.Confirm(GetDeleteQuestion(item)))
            return;

        DeleteItem(item);
        Reload(null);
    }

    private bool CanDelete() => Selected is not null;

    private void Reload(T? selected)
    {
        var items = LoadItems();
        Items.Clear();
        foreach (var item in items)
            Items.Add(item);
        Selected = selected is null ? Items.FirstOrDefault() : Items.FirstOrDefault(i => IsSame(i, selected));
    }
}
