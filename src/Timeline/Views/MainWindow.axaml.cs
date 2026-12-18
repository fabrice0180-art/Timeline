using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Timeline.Models;
using Timeline.ViewModels;

namespace Timeline.Views;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, Window> _open = new();
    private readonly List<NotificationWindow> _toasts = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Hook();
        Closing += (_, _) => Vm?.Save();
    }

    private MainViewModel? Vm => DataContext as MainViewModel;

    private void Hook()
    {
        if (Vm == null) return;
        Vm.FilingRequested += (mail, choices) => new FilingWindow(Vm, mail, choices).Show(this);
        Vm.NewMailArrived += ShowToast;
        Vm.OpenUrlRequested += OpenUrl;
        Vm.AttachmentRequested += OnAttachment;
        Vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.HasUnread)) UpdateIcon(); };
        UpdateIcon();
    }

    /// <summary>Icône avec pastille quand de nouveaux mails attendent (barre des tâches Windows).</summary>
    private void UpdateIcon()
    {
        try
        {
            var name = Vm?.HasUnread == true ? "timeline-notif.ico" : "timeline.ico";
            Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Timeline/Assets/" + name)));
        }
        catch { }
    }

    /// <summary>Une seule fenêtre par module ; elle s'ouvre par-dessus les mails ou l'agenda, qui restent derrière.</summary>
    private void ShowSingle(string key, Func<Window> create)
    {
        if (_open.TryGetValue(key, out var w))
        {
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
            return;
        }
        w = create();
        _open[key] = w;
        w.Closed += (_, _) => _open.Remove(key);
        w.Show(this);
    }

    // ---------- Alertes en bas à droite de l'écran ----------

    private void ShowToast(Mail m)
    {
        var toast = new NotificationWindow(m, () =>
        {
            if (Vm == null) return;
            Vm.IsMail = true;
            Vm.Search = "";
            Vm.SelectedNav = Vm.Nav[0];
            Vm.SelectedMail = m;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
            Activate();
        });
        toast.Closed += (_, _) => { _toasts.Remove(toast); Restack(); };
        _toasts.Add(toast);
        toast.Show();
        Restack();
    }

    private void Restack()
    {
        var screen = Screens.Primary ?? (Screens.All.Count > 0 ? Screens.All[0] : null);
        if (screen == null) return;
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var y = area.Bottom;
        foreach (var t in _toasts)
        {
            var w = (int)(NotificationWindow.ToastWidth * scale);
            var h = (int)((t.Bounds.Height > 0 ? t.Bounds.Height : 150) * scale);
            y -= h + (int)(12 * scale);
            t.Position = new Avalonia.PixelPoint(area.Right - w - (int)(16 * scale), y);
        }
    }

    /// <summary>Ouvre la pièce jointe avec l'application habituelle, ou l'enregistre où vous voulez.</summary>
    private async void OnAttachment(AttachmentInfo a, bool saveAs)
    {
        try
        {
            if (!System.IO.File.Exists(a.Path)) { if (Vm != null) Vm.Status = "Pièce jointe introuvable : relancez la synchronisation"; return; }
            if (!saveAs)
            {
                await Launcher.LaunchFileInfoAsync(new System.IO.FileInfo(a.Path));
                return;
            }
            var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = "Enregistrer la pièce jointe",
                SuggestedFileName = a.Name,
            });
            var dest = file?.TryGetLocalPath();
            if (dest == null) return;
            System.IO.File.Copy(a.Path, dest, true);
            if (Vm != null) Vm.Status = "Enregistré : " + dest;
        }
        catch (Exception ex)
        {
            if (Vm != null) Vm.Status = "Pièce jointe : " + ex.Message;
        }
    }

    private async void OpenUrl(string url)
    {
        try
        {
            var top = GetTopLevel(this);
            if (top != null) await top.Launcher.LaunchUriAsync(new Uri(url));
        }
        catch
        {
            if (Vm != null) Vm.Status = "Impossible d'ouvrir " + url;
        }
    }

    // ---------- Courrier ----------

    private void Compose_Click(object? sender, RoutedEventArgs e) => OpenCompose("", "", "", "");

    private void OpenCompose(string to, string cc, string subject, string body)
    {
        if (Vm == null) return;
        new ComposeWindow(Vm, to, cc, subject, body).Show(this);
    }

    private static string Quote(Mail m) =>
        "\n\n\n----- Message d'origine -----\nDe : " + m.From + " <" + m.FromEmail + ">\nObjet : " + m.Subject + "\n\n" + m.Body;

    private void Reply_Click(object? sender, RoutedEventArgs e)
    {
        var m = Vm?.SelectedMail;
        if (m == null) return;
        OpenCompose(m.FromEmail, "", "RE: " + m.Subject, Quote(m));
    }

    private void ReplyAll_Click(object? sender, RoutedEventArgs e) => Reply_Click(sender, e);

    private void Forward_Click(object? sender, RoutedEventArgs e)
    {
        var m = Vm?.SelectedMail;
        if (m == null) return;
        OpenCompose("", "", "TR: " + m.Subject, Quote(m));
    }

    private void EditAi_Click(object? sender, RoutedEventArgs e)
    {
        var m = Vm?.SelectedMail;
        if (m?.AiDraft == null) return;
        OpenCompose(m.FromEmail, "", "RE: " + m.Subject, m.AiDraft + Quote(m));
    }

    private void TaskFromMail_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm?.SelectedMail != null) Vm.AddTaskFromMail(Vm.SelectedMail);
    }

    private void Queue_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Vm.IsMail = true;
        Vm.SelectedNav = Vm.Nav[1];
    }

    // ---------- Teams ----------

    private void TeamsChat_Click(object? sender, RoutedEventArgs e)
    {
        var email = Vm?.SelectedMail?.FromEmail;
        OpenUrl(string.IsNullOrEmpty(email)
            ? "https://teams.microsoft.com/"
            : "https://teams.microsoft.com/l/chat/0/0?users=" + Uri.EscapeDataString(email));
    }

    private void TeamsOpen_Click(object? sender, RoutedEventArgs e) => OpenUrl("https://teams.microsoft.com/");

    private void TeamsMeeting_Click(object? sender, RoutedEventArgs e) => OpenUrl("https://teams.microsoft.com/l/meeting/new");

    // ---------- Fenêtres des modules ----------

    private void Contacts_Click(object? sender, RoutedEventArgs e) =>
        ShowSingle("contacts", () => new ContactsWindow(Vm!, OpenCompose, OpenUrl));

    private void Tasks_Click(object? sender, RoutedEventArgs e) =>
        ShowSingle("tasks", () => new TasksWindow(Vm!, OpenUrl));

    private void AddAccount_Click(object? sender, RoutedEventArgs e) =>
        ShowSingle("account", () => new AccountWindow(Vm!, OpenUrl, () => OpenSettings(2)));

    private void Accounts_Click(object? sender, RoutedEventArgs e) =>
        ShowSingle("accounts", () => new AccountsWindow(Vm!, () => AddAccount_Click(null, new RoutedEventArgs())));

    private void OpenSettings(int tab)
    {
        if (_open.TryGetValue("settings", out var w) && w is SettingsWindow sw) sw.SelectTab(tab);
        ShowSingle("settings", () => new SettingsWindow(Vm!, tab, OpenUrl));
    }

    private void Oof_Click(object? sender, RoutedEventArgs e) => OpenSettings(0);
    private void Signature_Click(object? sender, RoutedEventArgs e) => OpenSettings(1);
    private void Connections_Click(object? sender, RoutedEventArgs e) => OpenSettings(2);
    private void AiSettings_Click(object? sender, RoutedEventArgs e) => OpenSettings(3);
    private void Rules_Click(object? sender, RoutedEventArgs e) => OpenSettings(4);

    private void NewEvent_Click(object? sender, RoutedEventArgs e) =>
        ShowSingle("event", () => new EventWindow(Vm!));

    private void About_Click(object? sender, RoutedEventArgs e) =>
        ShowSingle("about", () => new AboutWindow());
}
