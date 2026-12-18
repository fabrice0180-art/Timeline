using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Timeline.Models;
using Timeline.Services;
using Timeline.ViewModels;

namespace Timeline.Views;

public partial class ComposeWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly List<string> _files = new();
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
        AddHandler(DragDrop.DropEvent, OnDrop);
        DragDrop.SetAllowDrop(this, true);
        RefreshFiles();
    }

    // ---------- Pièces jointes (bouton ou glisser-déposer) ----------

    private async void Attach_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Joindre des fichiers", AllowMultiple = true });
        foreach (var f in files)
        {
            var p = f.TryGetLocalPath();
            if (p != null && !_files.Contains(p)) _files.Add(p);
        }
        RefreshFiles();
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var items = e.Data.GetFiles();
        if (items == null) return;
        foreach (var f in items)
        {
            var p = f.TryGetLocalPath();
            if (p != null && File.Exists(p) && !_files.Contains(p)) _files.Add(p);
        }
        RefreshFiles();
    }

    private void RefreshFiles()
    {
        var chips = new List<Control>();
        foreach (var path in _files.ToList())
        {
            var size = new FileInfo(path).Length;
            var remove = new Button { Content = "✕", Padding = new Thickness(6, 0), Background = Avalonia.Media.Brushes.Transparent };
            remove.Click += (_, _) => { _files.Remove(path); RefreshFiles(); };
            chips.Add(new Border
            {
                Classes = { "card" }, Padding = new Thickness(10, 4), Margin = new Thickness(0, 0, 8, 6),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = "📎 " + Path.GetFileName(path) + "  ·  " + (size >= 1048576 ? (size / 1048576.0).ToString("0.0") + " Mo" : Math.Max(1, size / 1024) + " Ko"), VerticalAlignment = VerticalAlignment.Center },
                        remove,
                    },
                },
            });
        }
        AttachList.ItemsSource = chips;
        AttachList.IsVisible = chips.Count > 0;
        var total = _files.Sum(f => new FileInfo(f).Length);
        if (total > 20 * 1048576) Info.Text = "Attention : plus de 20 Mo de pièces jointes, beaucoup de messageries refusent au-delà de 20 à 25 Mo.";
    }

    // ---------- Mise en forme ----------

    private void Wrap(string before, string after)
    {
        var text = BodyBox.Text ?? "";
        var a = Math.Clamp(Math.Min(BodyBox.SelectionStart, BodyBox.SelectionEnd), 0, text.Length);
        var b = Math.Clamp(Math.Max(BodyBox.SelectionStart, BodyBox.SelectionEnd), 0, text.Length);
        var selected = text[a..b];
        if (selected.Length == 0) selected = "texte";
        BodyBox.Text = text[..a] + before + selected + after + text[b..];
        BodyBox.SelectionStart = a + before.Length;
        BodyBox.SelectionEnd = a + before.Length + selected.Length;
        BodyBox.Focus();
    }

    private void PrefixLines(Func<int, string> prefix)
    {
        var text = BodyBox.Text ?? "";
        var a = Math.Clamp(Math.Min(BodyBox.SelectionStart, BodyBox.SelectionEnd), 0, text.Length);
        var b = Math.Clamp(Math.Max(BodyBox.SelectionStart, BodyBox.SelectionEnd), 0, text.Length);
        var lineStart = a == 0 ? 0 : text.LastIndexOf('\n', a - 1) + 1;
        var lineEnd = text.IndexOf('\n', b);
        if (lineEnd < 0) lineEnd = text.Length;
        var lines = text[lineStart..lineEnd].Split('\n');
        for (var i = 0; i < lines.Length; i++) lines[i] = prefix(i) + lines[i];
        var block = string.Join("\n", lines);
        BodyBox.Text = text[..lineStart] + block + text[lineEnd..];
        BodyBox.CaretIndex = lineStart + block.Length;
        BodyBox.Focus();
    }

    private void Bold_Click(object? sender, RoutedEventArgs e) => Wrap("**", "**");
    private void Italic_Click(object? sender, RoutedEventArgs e) => Wrap("*", "*");
    private void Underline_Click(object? sender, RoutedEventArgs e) => Wrap("__", "__");
    private void Highlight_Click(object? sender, RoutedEventArgs e) => Wrap("==", "==");
    private void Title_Click(object? sender, RoutedEventArgs e) => PrefixLines(_ => "# ");
    private void Bullets_Click(object? sender, RoutedEventArgs e) => PrefixLines(_ => "• ");
    private void Numbers_Click(object? sender, RoutedEventArgs e) => PrefixLines(i => (i + 1) + ". ");

    private void Color_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (ColorBox == null || ColorBox.SelectedIndex < 0) return;
        var tag = new[] { "rouge", "vert", "bleu", "orange" }[ColorBox.SelectedIndex];
        Wrap("[" + tag + "]", "[/" + tag + "]");
        ColorBox.SelectedIndex = -1;
    }

    private void Body_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Meta)) return;
        switch (e.Key)
        {
            case Key.B: Wrap("**", "**"); e.Handled = true; break;
            case Key.I: Wrap("*", "*"); e.Handled = true; break;
            case Key.U: Wrap("__", "__"); e.Handled = true; break;
        }
    }

    private void Preview_Changed(object? sender, RoutedEventArgs e)
    {
        if (PreviewToggle == null || PreviewBorder == null || PreviewText == null) return;
        var on = PreviewToggle.IsChecked == true;
        PreviewBorder.IsVisible = on;
        BodyBox.IsVisible = !on;
        if (on)
        {
            PreviewText.Inlines ??= new Avalonia.Controls.Documents.InlineCollection();
            PreviewText.Inlines.Clear();
            foreach (var i in Markup.ToInlines(BodyBox.Text ?? "")) PreviewText.Inlines.Add(i);
        }
    }

    // ---------- Signature et envoi ----------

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
        if (CheckAttach.IsChecked == true && !_attachWarned && _files.Count == 0 &&
            (lower.Contains("ci-joint") || lower.Contains("en piece jointe") || lower.Contains("ci joint") || lower.Contains("vous trouverez joint")))
        {
            _attachWarned = true;
            Info.Text = "Vous parlez d'une pièce jointe mais aucune n'est jointe. Cliquez sur « Joindre un fichier », ou de nouveau sur Envoyer pour envoyer quand même.";
            return;
        }
        MailAccount? account = _vm.Accounts.Count > 0 ? _vm.Accounts[Math.Max(0, FromBox.SelectedIndex)] : null;
        SendButton.IsEnabled = false;
        Info.Text = "Envoi en cours…";
        try
        {
            var result = await _vm.SendAsync(account, to, CcBox.Text ?? "", SubjectBox.Text ?? "", body, Important.IsChecked == true, _files.ToList());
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
