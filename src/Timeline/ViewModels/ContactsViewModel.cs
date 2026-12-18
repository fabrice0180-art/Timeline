using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Timeline.Models;
using Timeline.Services;

namespace Timeline.ViewModels;

public partial class ContactsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public ObservableCollection<Contact> Shown { get; } = new();

    [ObservableProperty] private string _search = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasContact))] private Contact? _selected;
    public bool HasContact => Selected != null;

    public ContactsViewModel(MainViewModel main)
    {
        _main = main;
        Refresh();
        Selected = Shown.FirstOrDefault();
    }

    partial void OnSearchChanged(string value) => Refresh();

    private void Refresh()
    {
        var keep = Selected;
        var w = Filer.Norm(Search).Trim();
        Shown.Clear();
        foreach (var c in _main.Contacts
                     .Where(c => w.Length == 0 || Filer.Norm(c.Name + " " + c.Email + " " + c.Company).Contains(w))
                     .OrderByDescending(c => c.Favorite).ThenBy(c => c.Name))
            Shown.Add(c);
        if (keep != null && Shown.Contains(keep)) Selected = keep;
    }

    [RelayCommand]
    private void Add()
    {
        var c = new Contact { Name = "Nouveau contact" };
        _main.Contacts.Add(c);
        Search = "";
        Refresh();
        Selected = c;
        _main.Save();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected == null) return;
        _main.Contacts.Remove(Selected);
        Refresh();
        Selected = Shown.FirstOrDefault();
        _main.Save();
    }

    [RelayCommand]
    private void ToggleFavorite()
    {
        if (Selected == null) return;
        Selected.Favorite = !Selected.Favorite;
        Refresh();
        _main.Save();
    }

    public void Save() => _main.Save();
}

public partial class TasksViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public ObservableCollection<TaskItem> Shown { get; } = new();
    public string[] Priorities { get; } = { "Basse", "Normale", "Haute" };

    [ObservableProperty] private string _newTitle = "";
    [ObservableProperty] private string _newDue = "";
    [ObservableProperty] private bool _showDone = true;
    [ObservableProperty] private string _counter = "";

    public TasksViewModel(MainViewModel main)
    {
        _main = main;
        Refresh();
    }

    partial void OnShowDoneChanged(bool value) => Refresh();

    public void Refresh()
    {
        Shown.Clear();
        foreach (var t in _main.Tasks.Where(t => ShowDone || !t.Done).OrderBy(t => t.Done))
        {
            t.PropertyChanged -= OnTaskChanged;
            t.PropertyChanged += OnTaskChanged;
            Shown.Add(t);
        }
        var left = _main.Tasks.Count(t => !t.Done);
        Counter = left == 0 ? "Tout est fait" : left + " tâche(s) à faire";
    }

    private void OnTaskChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TaskItem.Done))
        {
            var left = _main.Tasks.Count(t => !t.Done);
            Counter = left == 0 ? "Tout est fait" : left + " tâche(s) à faire";
        }
        _main.Save();
    }

    [RelayCommand]
    private void Add()
    {
        if (string.IsNullOrWhiteSpace(NewTitle)) return;
        _main.Tasks.Insert(0, new TaskItem { Title = NewTitle.Trim(), Due = NewDue.Trim() });
        NewTitle = "";
        NewDue = "";
        Refresh();
        _main.Save();
    }

    [RelayCommand]
    private void Delete(TaskItem? t)
    {
        if (t == null) return;
        _main.Tasks.Remove(t);
        Refresh();
        _main.Save();
    }

    [RelayCommand]
    private void ClearDone()
    {
        foreach (var t in _main.Tasks.Where(t => t.Done).ToList()) _main.Tasks.Remove(t);
        Refresh();
        _main.Save();
    }
}
