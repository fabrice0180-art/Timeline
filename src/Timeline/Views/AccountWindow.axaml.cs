using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Timeline.Models;
using Timeline.Services;
using Timeline.ViewModels;

namespace Timeline.Views;

public partial class AccountWindow : Window
{
    private readonly MainViewModel _vm;
    private string _lastDomain = "";
    private bool _loading;
    private ServerGuess? _guess;

    public AccountWindow(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        SecretText.Text = "Votre mot de passe n'est jamais écrit dans les réglages : il est rangé dans " + SecretStore.Where + ".";
        foreach (var box in new[] { InHost, OutHost, EmailBox, PasswordBox, UserBox })
            box.TextChanged += (_, _) => SaveButton.IsEnabled = false;
    }

    private static MailSecurity Sec(ComboBox c) => c.SelectedIndex switch { 1 => MailSecurity.StartTls, 2 => MailSecurity.None, _ => MailSecurity.Ssl };
    private static int SecIndex(MailSecurity s) => s switch { MailSecurity.StartTls => 1, MailSecurity.None => 2, _ => 0 };

    private async void Email_LostFocus(object? sender, RoutedEventArgs e)
    {
        var email = (EmailBox.Text ?? "").Trim();
        var domain = ServerDetect.Domain(email);
        if (domain.Length == 0 || domain == _lastDomain) return;
        _lastDomain = domain;
        SourceText.Text = "Recherche des serveurs…";
        _guess = await ServerDetect.GuessAsync(email);
        ApplyGuess();
        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = email;
        if (string.IsNullOrWhiteSpace(UserBox.Text)) UserBox.Text = email;
    }

    private void ApplyGuess()
    {
        if (_guess == null) return;
        _loading = true;
        var pop = PopRadio.IsChecked == true && !string.IsNullOrEmpty(_guess.PopHost);
        InHost.Text = pop ? _guess.PopHost : _guess.ImapHost;
        InPort.Value = pop ? _guess.PopPort : _guess.ImapPort;
        InSec.SelectedIndex = 0;
        OutHost.Text = _guess.SmtpHost;
        OutPort.Value = _guess.SmtpPort;
        OutSec.SelectedIndex = SecIndex(_guess.SmtpSecurity);
        SourceText.Text = "Serveurs : " + _guess.Source;
        NoteBorder.IsVisible = _guess.Warning != null;
        NoteText.Text = _guess.Warning ?? "";
        _loading = false;
        UpdateDanger();
    }

    private void Kind_Changed(object? sender, RoutedEventArgs e)
    {
        if (PopRadio == null || LeaveCopy == null) return;
        LeaveCopy.IsVisible = PopRadio.IsChecked == true;
        if (_guess != null) ApplyGuess();
        else
        {
            InPort.Value = PopRadio.IsChecked == true ? (Sec(InSec) == MailSecurity.Ssl ? 995 : 110) : (Sec(InSec) == MailSecurity.Ssl ? 993 : 143);
        }
        SaveButton.IsEnabled = false;
    }

    private void Sec_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (InPort == null || OutPort == null) return;
        if (!_loading)
        {
            var pop = PopRadio.IsChecked == true;
            if (sender == InSec) InPort.Value = Sec(InSec) == MailSecurity.Ssl ? (pop ? 995 : 993) : (pop ? 110 : 143);
            if (sender == OutSec) OutPort.Value = Sec(OutSec) switch { MailSecurity.Ssl => 465, MailSecurity.StartTls => 587, _ => 25 };
            SaveButton.IsEnabled = false;
        }
        UpdateDanger();
    }

    private void UpdateDanger()
    {
        if (DangerBorder == null || InSec == null || OutSec == null) return;
        DangerBorder.IsVisible = Sec(InSec) == MailSecurity.None || Sec(OutSec) == MailSecurity.None;
    }

    private MailAccount Build() => new()
    {
        Name = string.IsNullOrWhiteSpace(NameBox.Text) ? (EmailBox.Text ?? "").Trim() : NameBox.Text!.Trim(),
        Email = (EmailBox.Text ?? "").Trim(),
        UserName = (UserBox.Text ?? "").Trim(),
        IncomingKind = PopRadio.IsChecked == true ? IncomingKind.Pop3 : IncomingKind.Imap,
        IncomingHost = (InHost.Text ?? "").Trim(),
        IncomingPort = (int)(InPort.Value ?? 993),
        IncomingSecurity = Sec(InSec),
        SmtpHost = (OutHost.Text ?? "").Trim(),
        SmtpPort = (int)(OutPort.Value ?? 465),
        SmtpSecurity = Sec(OutSec),
        LeaveOnServer = LeaveCopy.IsChecked == true,
        Color = Palette[_vm.Accounts.Count % Palette.Length],
    };

    private static readonly string[] Palette = { "#0E7C86", "#0F6CBD", "#D93025", "#6B46C1", "#C2410C" };

    private async void Test_Click(object? sender, RoutedEventArgs e)
    {
        var a = Build();
        var pwd = PasswordBox.Text ?? "";
        if (a.Email.Length == 0 || pwd.Length == 0 || a.IncomingHost.Length == 0 || a.SmtpHost.Length == 0)
        {
            ShowResult(false, "Renseignez l'adresse, le mot de passe et les deux serveurs.");
            return;
        }
        TestButton.IsEnabled = false;
        ShowResult(true, "Connexion en cours…");
        try
        {
            var (ok, lines) = await MailService.TestAsync(a, pwd);
            ShowResult(ok, string.Join("\n", lines) + (ok ? "\n\nTout fonctionne : vous pouvez enregistrer le compte." : ""));
            SaveButton.IsEnabled = ok;
        }
        catch (Exception ex)
        {
            ShowResult(false, MailService.Explain(ex));
        }
        TestButton.IsEnabled = true;
    }

    private void ShowResult(bool ok, string text)
    {
        ResultBorder.IsVisible = true;
        ResultText.Text = text;
        ResultText.Foreground = ok ? new SolidColorBrush(Color.Parse("#13202F")) : new SolidColorBrush(Color.Parse("#8E1418"));
    }

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        _vm.AddAccount(Build(), PasswordBox.Text ?? "");
        _vm.Status = "Compte ajouté : relève des messages en cours…";
        Close();
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();
}
