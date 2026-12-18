using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Timeline.ViewModels;

namespace Timeline.Views;

public partial class ContactsWindow : Window
{
    private readonly ContactsViewModel _vm;
    private readonly Action<string, string, string, string> _compose;
    private readonly Action<string> _openUrl;

    public ContactsWindow(MainViewModel main, Action<string, string, string, string> compose, Action<string> openUrl)
    {
        _vm = new ContactsViewModel(main);
        _compose = compose;
        _openUrl = openUrl;
        DataContext = _vm;
        InitializeComponent();
        Closed += (_, _) => _vm.Save();
    }

    private string Email => _vm.Selected?.Email ?? "";

    private void Mail_Click(object? sender, RoutedEventArgs e) => _compose(Email, "", "", "");

    private void TeamsChat_Click(object? sender, RoutedEventArgs e) =>
        _openUrl("https://teams.microsoft.com/l/chat/0/0?users=" + Uri.EscapeDataString(Email));

    private void TeamsCall_Click(object? sender, RoutedEventArgs e) =>
        _openUrl("https://teams.microsoft.com/l/call/0/0?users=" + Uri.EscapeDataString(Email));

    private void Field_LostFocus(object? sender, RoutedEventArgs e) => _vm.Save();
}
