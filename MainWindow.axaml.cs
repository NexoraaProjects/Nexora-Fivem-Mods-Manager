using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Nexora;

public partial class MainWindow : Window
{
    static readonly string[] Pages = { "Dashboard", "Mods", "Graphics", "Sounds", "Weapons", "Plugins", "Cleaner", "Downloads", "Settings" };

    public MainWindow()
    {
        InitializeComponent();
        Nav.ItemsSource = Pages;
        Nav.SelectedIndex = 0;
    }

    void OnNavigate(object? sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not string page) return;
        PageTitle.Text = page;
        PageNote.Text = page == "Mods"
            ? "Installing mods arrives in phase 3. Keep using the old app until then."
            : "This page isn't built yet.";
    }

    void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void OnMaximize(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void OnClose(object? sender, RoutedEventArgs e) => Close();
}
