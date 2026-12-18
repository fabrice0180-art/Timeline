using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Timeline.ViewModels;

namespace Timeline.Views;

public partial class TasksWindow : Window
{
    private readonly TasksViewModel _vm;
    private readonly MainViewModel _main;
    private readonly Action<string> _openUrl;

    public TasksWindow(MainViewModel main, Action<string> openUrl)
    {
        _main = main;
        _vm = new TasksViewModel(main);
        _openUrl = openUrl;
        DataContext = _vm;
        InitializeComponent();
        main.Tasks.CollectionChanged += (_, _) => _vm.Refresh();
        Closed += (_, _) => main.Save();
    }

    private void New_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) _vm.AddCommand.Execute(null);
    }

    /// <summary>Ouvre Teams avec la liste des tâches à faire copiée dans le presse-papiers, prête à coller.</summary>
    private async void Teams_Click(object? sender, RoutedEventArgs e)
    {
        var text = "Tâches à faire :\n" + string.Join("\n", _main.Tasks.Where(t => !t.Done).Select(t => "• " + t.Title + (string.IsNullOrEmpty(t.Due) ? "" : " (" + t.Due + ")")));
        try
        {
            var clip = GetTopLevel(this)?.Clipboard;
            if (clip != null) await clip.SetTextAsync(text);
        }
        catch { }
        _openUrl("https://teams.microsoft.com/");
        _main.Status = "Liste des tâches copiée : collez-la dans la conversation Teams (Ctrl+V)";
    }
}
