using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Timeline.Models;
using Timeline.ViewModels;

namespace Timeline.Views;

/// <summary>Nouveau rendez-vous ou réunion Teams, enregistré dans l'agenda Microsoft 365 ou Google.</summary>
public class EventWindow : Window
{
    public EventWindow(MainViewModel vm)
    {
        Ui.Base(this, "Nouveau rendez-vous", 560, 600);
        var cloud = vm.Accounts.Where(a => a.IsOAuth).ToList();

        var title = new TextBox { Watermark = "Objet (ex. : Point qualité Orion)" };
        var date = new CalendarDatePicker { SelectedDate = DateTime.Today, HorizontalAlignment = HorizontalAlignment.Stretch };
        var time = new TimePicker { SelectedTime = new TimeSpan(Math.Min(DateTime.Now.Hour + 1, 18), 0, 0), ClockIdentifier = "24HourClock", MinuteIncrement = 15 };
        var durations = new[] { ("30 minutes", 30), ("1 heure", 60), ("1 h 30", 90), ("2 heures", 120), ("Demi-journée", 240) };
        var duration = new ComboBox { ItemsSource = durations.Select(d => d.Item1).ToList(), SelectedIndex = 1, HorizontalAlignment = HorizontalAlignment.Stretch };
        var place = new TextBox { Watermark = "Lieu (facultatif)" };
        var attendees = new TextBox { Watermark = "Participants : adresses séparées par « ; »" };
        var teams = new CheckBox { Content = "Réunion Teams (lien créé automatiquement avec Microsoft 365)", IsChecked = cloud.Any(a => a.Provider == "microsoft") };
        var account = new ComboBox
        {
            ItemsSource = cloud.Count > 0 ? cloud.Select(a => a.Name).ToList() : new() { "Agenda d'exemple (aucun compte Microsoft ou Google)" },
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var info = Ui.Text("", 12, false, "#5A6B80");
        var save = new Button { Content = "Enregistrer" };
        save.Classes.Add("primary");
        save.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(title.Text)) { info.Text = "Indiquez l'objet du rendez-vous."; return; }
            var start = (date.SelectedDate ?? DateTime.Today).Date + (time.SelectedTime ?? new TimeSpan(9, 0, 0));
            var end = start.AddMinutes(durations[Math.Max(0, duration.SelectedIndex)].Item2);
            MailAccount? acc = cloud.Count > 0 ? cloud[Math.Max(0, account.SelectedIndex)] : null;
            save.IsEnabled = false;
            info.Text = "Enregistrement…";
            try
            {
                vm.Status = await vm.CreateEventAsync(acc, title.Text.Trim(), start, end, place.Text ?? "", teams.IsChecked == true, attendees.Text ?? "");
                Close();
            }
            catch (Exception ex)
            {
                info.Text = "Impossible : " + ex.Message;
                save.IsEnabled = true;
            }
        };

        Control Row(string label, Control c) => new StackPanel { Spacing = 4, Children = { Ui.Text(label, 12, true, "#5A6B80"), c } };

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 12,
                Children =
                {
                    Ui.Text("Nouveau rendez-vous", 22, true),
                    Row("Objet", title),
                    new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,*,*"),
                        Children =
                        {
                            Row("Date", date),
                            new ContentControl { [Grid.ColumnProperty] = 1, Margin = new Thickness(8, 0), Content = Row("Heure", time) },
                            new ContentControl { [Grid.ColumnProperty] = 2, Content = Row("Durée", duration) },
                        },
                    },
                    Row("Lieu", place),
                    Row("Participants", attendees),
                    teams,
                    Row("Agenda", account),
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, Ui.Btn("Annuler", "ghost", (_, _) => Close()) } },
                    info,
                },
            },
        };
    }
}
