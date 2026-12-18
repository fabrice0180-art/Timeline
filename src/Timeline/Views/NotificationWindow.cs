using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Timeline.Models;

namespace Timeline.Views;

/// <summary>Alerte de nouveau mail en bas à droite de l'écran, au-dessus des autres applications.</summary>
public class NotificationWindow : Window
{
    public const double ToastWidth = 360;

    public NotificationWindow(Mail m, Action open)
    {
        Width = ToastWidth;
        SizeToContent = SizeToContent.Height;
        SystemDecorations = SystemDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };

        var openBtn = new Button { Content = "Ouvrir", Classes = { "primary" }, Padding = new Thickness(12, 5) };
        var closeBtn = new Button { Content = "Fermer", Classes = { "ghost" }, Padding = new Thickness(12, 5) };
        openBtn.Click += (_, _) => { open(); Close(); };
        closeBtn.Click += (_, _) => Close();

        Content = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#DCE3EC")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(4),
            BoxShadow = BoxShadows.Parse("0 6 20 0 #33000000"),
            Child = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("6,*"),
                Children =
                {
                    new Border { Background = new SolidColorBrush(Color.Parse("#0E7C86")), CornerRadius = new CornerRadius(12, 0, 0, 12) },
                    new StackPanel
                    {
                        [Grid.ColumnProperty] = 1,
                        Margin = new Thickness(14, 12),
                        Spacing = 4,
                        Children =
                        {
                            new TextBlock { Text = AppInfo.Product + " · " + m.Account + " · à l'instant", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#5A6B80")) },
                            new TextBlock { Text = m.From, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = m.Subject, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = m.Preview, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxHeight = 34, Foreground = new SolidColorBrush(Color.Parse("#5A6B80")) },
                            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0), Children = { openBtn, closeBtn } },
                        },
                    },
                },
            },
        };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
        timer.Tick += (_, _) => { timer.Stop(); if (!IsPointerOver) Close(); else timer.Start(); };
        Opened += (_, _) => timer.Start();
    }
}
