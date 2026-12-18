using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Timeline.Models;
using Timeline.Services;
using Timeline.ViewModels;

namespace Timeline.Views;

public partial class ComposeWindow : Window
{
    private readonly MainViewModel _vm;
    private bool _attachWarned;

    public ComposeWindow(MainViewModel vm, string to, string cc, string subject, string body)
    {
        _vm = vm;
        InitializeComponent();
        FromBox.ItemsSource = vm.Accounts.Count > 0
            ? vm.Accounts.Select(a => a.Name + " <" + a.Email + ">").ToList()
            : new[] { "Démonstration (aucun compte ajouté)" }.ToList();
        FromBox.SelectedIndex = 0;
        ToBox.Text = to;
        CcBox.Text = cc;
        SubjectBox.Text = subject;
        BodyBox.Text = body;
        if (!string.IsNullOrEmpty(subject)) Title = subject + " · " + AppInfo.Product;
        Opened += (_, _) => (string.IsNullOrEmpty(to) ? ToBox : BodyBox).Focus();
    }

    private void Signature_Click(object? sender, RoutedEventArgs e)
    {
        var sig = "\n\n" + _vm.Signature;
        var text = BodyBox.Text ?? "";
        var idx = text.IndexOf("\n\n\n----- Message d'origine", StringComparison.Ordinal);
        BodyBox.Text = idx >= 0 ? text.Insert(idx, sig) : text + sig;
    }

    private async void Send_Click(object? sender, RoutedEventArgs e)
    {
        var to = ToBox.Text ?? "";
        if (string.IsNullOrWhiteSpace(to)) { Info.Text = "Indiquez au moins un destinataire."; return; }
        var body = BodyBox.Text ?? "";
        var lower = Filer.Norm(body.Split("----- Message d'origine")[0]);
        if (CheckAttach.IsChecked == true && !_attachWarned && (lower.Contains("ci-joint") || lower.Contains("en piece jointe") || lower.Contains("ci joint")))
        {
            _attachWarned = true;
            Info.Text = "Vous parlez d'une pièce jointe mais aucune n'est jointe. Cliquez de nouveau sur Envoyer pour envoyer quand même. (Les pièces jointes arrivent dans la prochaine version.)";
            return;
        }
        MailAccount? account = _vm.Accounts.Count > 0 ? _vm.Accounts[Math.Max(0, FromBox.SelectedIndex)] : null;
        SendButton.IsEnabled = false;
        Info.Text = "Envoi en cours…";
        try
        {
            var result = await _vm.SendAsync(account, to, CcBox.Text ?? "", SubjectBox.Text ?? "", body, Important.IsChecked == true);
            _vm.Status = result;
            Close();
        }
        catch (Exception ex)
        {
            Info.Text = "Envoi impossible : " + MailService.Explain(ex);
            SendButton.IsEnabled = true;
        }
    }
}
