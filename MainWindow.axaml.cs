using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nexora;

public partial class MainWindow : Window
{
    // page name and its Windows icon-font glyph
    static readonly (string Name, string Glyph)[] Items =
    {
        ("Dashboard", "\uE80F"), ("Mods", "\uEA86"), ("Scripts", "\uE943"), ("Sounds", "\uE767"),
        ("Downloads", "\uE896"), ("Settings", "\uE713"), ("System Data", "\uEDA2"), ("About", "\uE946")
    };

    public MainWindow()
    {
        InitializeComponent();
        foreach (var (name, glyph) in Items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = name });
            Nav.Items.Add(new ListBoxItem { Content = row, Tag = name });
        }
        Nav.SelectedIndex = 0;
    }

    void OnNavigate(object? sender, SelectionChangedEventArgs e) => ShowPage(Nav.SelectedItem);

    void ShowPage(object? item)
    {
        if (item is ListBoxItem { Tag: string name }) Page.Content = Pages.Build(name, Go);
    }

    void Go(string name)
    {
        var index = Array.FindIndex(Items, x => x.Name == name);
        if (Nav.SelectedIndex == index) ShowPage(Nav.SelectedItem);
        else Nav.SelectedIndex = index;
    }

    void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void OnMaximize(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
