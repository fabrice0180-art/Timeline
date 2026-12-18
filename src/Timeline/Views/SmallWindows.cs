using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Timeline.Models;
using Timeline.ViewModels;

namespace Timeline.Views;

internal static class Ui
{
    public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static Window Base(Window w, string title, double width, double height)
    {
        w.Title = title + " · " + AppInfo.Product;
        w.Width = width;
        w.Height = height;
        w.MinWidth = 420;
        w.MinHeight = 300;
        w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        w.Background = Brush("#F5F7FA");
        try { w.Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Timeline/Assets/timeline.ico"))); } catch { }
        return w;
    }

    public static Button Btn(string text, string cls, EventHandler<Avalonia.Interactivity.RoutedEventArgs> click)
    {
        var b = new Button { Content = text };
        b.Classes.Add(cls);
        b.Click += click;
        return b;
    }

    public static TextBlock Text(string text, double size = 14, bool bold = false, string color = "#13202F") =>
        new() { Text = text, FontSize = size, FontWeight = bold ? FontWeight.Bold : FontWeight.Normal, Foreground = Brush(color), TextWrapping = TextWrapping.Wrap };
}

/// <summary>Liste des comptes : ajout et suppression.</summary>
public class AccountsWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly StackPanel _list = new() { Spacing = 8 };

    public AccountsWindow(MainViewModel vm, Action addAccount)
    {
        _vm = vm;
        Ui.Base(this, "Comptes", 640, 480);
        Content = new DockPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new StackPanel
                {
                    [DockPanel.DockProperty] = Dock.Top, Spacing = 6, Margin = new Thickness(0, 0, 0, 14),
                    Children =
                    {
                        Ui.Text("Vos comptes de messagerie", 22, true),
                        Ui.Text("Les mots de passe sont rangés dans " + Services.SecretStore.Where + ", jamais dans les réglages.", 12, false, "#5A6B80"),
                    },
                },
                new StackPanel
                {
                    [DockPanel.DockProperty] = Dock.Bottom, Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 14, 0, 0),
                    Children = { Ui.Btn("Ajouter un compte", "primary", (_, _) => addAccount()), Ui.Btn("Fermer", "ghost", (_, _) => Close()) },
                },
                new ScrollViewer { Content = _list },
            },
        };
        vm.Accounts.CollectionChanged += (_, _) => Fill();
        Fill();
    }

    private void Fill()
    {
        _list.Children.Clear();
        if (_vm.Accounts.Count == 0)
            _list.Children.Add(Ui.Text("Aucun compte pour l'instant : Timeline affiche une démonstration.", 13, false, "#5A6B80"));
        foreach (var a in _vm.Accounts.ToList())
        {
            var remove = Ui.Btn("Supprimer", "ghost", (_, _) => _vm.RemoveAccount(a));
            _list.Children.Add(new Border
            {
                Classes = { "card" },
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                    Children =
                    {
                        new Ellipse { Width = 12, Height = 12, Fill = a.Brush, Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center },
                        new StackPanel
                        {
                            [Grid.ColumnProperty] = 1, Spacing = 2,
                            Children = { Ui.Text(a.Name, 14, true), Ui.Text(a.Email, 12, false, "#5A6B80"), Ui.Text(a.Summary, 12, false, "#5A6B80") },
                        },
                        new ContentControl { [Grid.ColumnProperty] = 2, Content = remove, VerticalAlignment = VerticalAlignment.Center },
                    },
                },
            });
        }
    }
}

/// <summary>Réponses automatiques et signature.</summary>
public class SettingsWindow : Window
{
    public SettingsWindow(MainViewModel vm, int tab)
    {
        Ui.Base(this, "Réglages", 640, 520);
        DataContext = vm;

        var oofOn = new CheckBox { Content = "Envoyer des réponses automatiques (absence)" };
        oofOn.Bind(CheckBox.IsCheckedProperty, new Avalonia.Data.Binding(nameof(MainViewModel.OofOn)) { Mode = Avalonia.Data.BindingMode.TwoWay });
        var oofText = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 200 };
        oofText.Bind(TextBox.TextProperty, new Avalonia.Data.Binding(nameof(MainViewModel.OofMessage)) { Mode = Avalonia.Data.BindingMode.TwoWay });
        var sigText = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 200 };
        sigText.Bind(TextBox.TextProperty, new Avalonia.Data.Binding(nameof(MainViewModel.Signature)) { Mode = Avalonia.Data.BindingMode.TwoWay });

        var tabs = new TabControl
        {
            Items =
            {
                new TabItem
                {
                    Header = "Réponses automatiques", FontSize = 14,
                    Content = new StackPanel
                    {
                        Spacing = 10, Margin = new Thickness(4, 12),
                        Children =
                        {
                            oofOn, oofText,
                            Ui.Text("Un bandeau vous rappelle que l'absence est active. L'envoi par le serveur, même ordinateur éteint, arrive avec la connexion Microsoft 365 et Gmail.", 12, false, "#5A6B80"),
                        },
                    },
                },
                new TabItem
                {
                    Header = "Signature", FontSize = 14,
                    Content = new StackPanel
                    {
                        Spacing = 10, Margin = new Thickness(4, 12),
                        Children = { Ui.Text("Insérée avec le bouton « Insérer la signature » du nouveau message.", 12, false, "#5A6B80"), sigText },
                    },
                },
            },
            SelectedIndex = tab,
        };

        Content = new DockPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                new StackPanel
                {
                    [DockPanel.DockProperty] = Dock.Bottom, Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 12, 0, 0),
                    Children = { Ui.Btn("Enregistrer et fermer", "primary", (_, _) => { vm.Save(); Close(); }) },
                },
                tabs,
            },
        };
        Closed += (_, _) => vm.Save();
    }
}

/// <summary>« Où classer ce message ? » : choix proposés par l'IA, « Autre dossier » et création de dossier.</summary>
public class FilingWindow : Window
{
    public FilingWindow(MainViewModel vm, Mail mail, System.Collections.Generic.List<FilingChoice> choices)
    {
        Ui.Base(this, "Où classer ce message ?", 560, 560);
        var remember = new CheckBox { Content = "Toujours classer les mails de cet expéditeur ici", IsChecked = true };
        var list = new StackPanel { Spacing = 8 };

        if (choices.Count == 0)
            list.Children.Add(Ui.Text("L'IA n'a pas trouvé de dossier évident pour ce message.", 13, false, "#5A6B80"));
        foreach (var c in choices)
        {
            var b = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 8) };
            b.Classes.Add("ghost");
            b.Content = new StackPanel { Spacing = 2, Children = { Ui.Text(c.Label, 14, true), Ui.Text(c.Reason, 12, false, "#5A6B80") } };
            b.Click += (_, _) => { vm.MoveTo(mail, c.Folder.Path, remember.IsChecked == true); vm.Status = "Classé dans « " + c.Folder.Path + " »"; Close(); };
            list.Children.Add(b);
        }

        var other = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = vm.ArchiveFolders.Select(f => f.Path).OrderBy(p => p).ToList(), PlaceholderText = "Choisir un dossier…" };
        var otherBtn = Ui.Btn("Classer ici", "primary", (_, _) =>
        {
            if (other.SelectedItem is string p) { vm.MoveTo(mail, p, remember.IsChecked == true); vm.Status = "Classé dans « " + p + " »"; Close(); }
        });
        var newName = new TextBox { Watermark = "Nom du nouveau dossier (dans Archives)" };
        var newBtn = Ui.Btn("Créer et classer", "ghost", (_, _) =>
        {
            var n = (newName.Text ?? "").Trim().Replace("/", "-");
            if (n.Length == 0) return;
            var path = "Archives/" + n;
            vm.MoveTo(mail, path, remember.IsChecked == true);
            vm.Status = "Dossier « " + path + " » créé et message classé";
            Close();
        });

        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 12,
                Children =
                {
                    Ui.Text("Où classer ce message ?", 20, true),
                    Ui.Text(mail.From + " — " + mail.Subject, 13, false, "#5A6B80"),
                    Ui.Text("Propositions de l'IA", 12, true, "#5A6B80"),
                    list,
                    Ui.Text("Autre dossier", 12, true, "#5A6B80"),
                    new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { other, new ContentControl { [Grid.ColumnProperty] = 1, Margin = new Thickness(8, 0, 0, 0), Content = otherBtn } } },
                    new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { newName, new ContentControl { [Grid.ColumnProperty] = 1, Margin = new Thickness(8, 0, 0, 0), Content = newBtn } } },
                    remember,
                    Ui.Btn("Laisser dans la boîte de réception", "ghost", (_, _) => Close()),
                },
            },
        };
    }
}

/// <summary>Version et notes de version.</summary>
public class AboutWindow : Window
{
    public AboutWindow()
    {
        Ui.Base(this, "Notes de version", 620, 600);
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 10 };
        panel.Children.Add(Ui.Text(AppInfo.FullName, 24, true));
        panel.Children.Add(Ui.Text("Éditeur : " + AppInfo.Publisher + ". Le nom suit l'année de l'édition (Timeline 2028 l'an prochain) et le numéro de version continue.", 13, false, "#5A6B80"));
        foreach (var (v, date, items) in AppInfo.Changelog)
        {
            panel.Children.Add(Ui.Text("Version " + v + " · " + date, 15, true, "#0A5C63"));
            foreach (var i in items) panel.Children.Add(Ui.Text("• " + i, 13));
        }
        Content = new ScrollViewer { Content = panel };
    }
}
