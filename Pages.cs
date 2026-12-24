using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nexora;

static class Pages
{
    static readonly string FiveM = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM");
    static string FiveMExe => Path.Combine(FiveM, "FiveM.exe");
    static string FiveMMods => Path.Combine(FiveM, "FiveM.app", "mods");

    static TextBlock Text(string s, double size = 14, bool bold = false) => new()
    {
        Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeight.Bold : FontWeight.Normal
    };

    static StackPanel Stack(params Control[] items)
    {
        var p = new StackPanel { Spacing = 14 };
        p.Children.AddRange(items);
        return p;
    }

    static WrapPanel Row(params Control[] items)
    {
        var p = new WrapPanel();
        foreach (var i in items) { i.Margin = new Thickness(0, 0, 10, 10); p.Children.Add(i); }
        return p;
    }

    static Border Card(params Control[] items) => new()
    {
        Background = Theme.Card, CornerRadius = new CornerRadius(12), Padding = new Thickness(18),
        Child = Stack(items)
    };

    static Button Btn(string label, Action? click, bool accent = false)
    {
        var b = new Button
        {
            Content = label, Padding = new Thickness(20, 10), CornerRadius = new CornerRadius(8),
            Background = accent ? Theme.Accent : Theme.Card, IsEnabled = click != null
        };
        b.Classes.Add(accent ? "accent" : "card");
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    static Control Tabs(string[] names, Func<string, Control> body)
    {
        var host = new ContentControl();
        var bar = new WrapPanel();
        void Select(int index)
        {
            bar.Children.Clear();
            for (var i = 0; i < names.Length; i++)
            {
                var n = i;
                var b = Btn(names[i], () => Select(n), i == index);
                b.Margin = new Thickness(0, 0, 10, 0);
                bar.Children.Add(b);
            }
            host.Content = body(names[index]);
        }
        Select(0);
        return Stack(bar, host);
    }

    static Control Empty(string title, string note) => Card(Text(title, 22, true), Text(note));

    static void Open(string path, TextBlock status)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); status.Text = ""; }
        catch (Exception e) when (e is Win32Exception or IOException) { status.Text = e.Message; }
    }

    public static Control Build(string page, Action<string> go) => page switch
    {
        "Dashboard" => Dashboard(go),
        "Mods" or "Scripts" or "Sounds" => Content(page),
        "Downloads" => Stack(Text("Downloads", 28, true), Tabs(new[] { "All", "Mods", "Scripts", "Sounds" },
            _ => Empty("No downloads", "The download manager isn't built yet."))),
        "Settings" => Settings(),
        "System Data" => SystemData(),
        _ => Stack(Text("About", 28, true), Card(Text("NEXORA", 24, true),
            Text("FiveM mods manager, in development."), Text("Manage. Play. Enjoy.")))
    };

    static Control Content(string page) => Stack(Text(page, 28, true),
        Tabs(new[] { "Discover", "Downloaded", "Downloading" }, tab => tab switch
        {
            "Discover" => Empty("// SOON \\\\", "Nothing can be browsed or uploaded here yet."),
            "Downloaded" => Empty("Nothing here yet", "The shared library isn't built yet."),
            _ => Empty("Nothing downloading", "The download manager isn't built yet.")
        }));

    static Control Dashboard(Action<string> go)
    {
        var status = Text("");
        var found = File.Exists(FiveMExe);
        var banner = new Border
        {
            Background = Theme.Banner, CornerRadius = new CornerRadius(14), Padding = new Thickness(32),
            Child = Stack(Text("Welcome to", 18), Text("NEXORA", 52, true),
                Text("Manage your mods, scripts and sounds with ease."))
        };
        var game = Card(Text("Game Status", 18, true),
            Text(found ? "✓ FiveM found" : "FiveM not found", 20, true),
            Text(found ? FiveM : "Install FiveM in its default location, then check again."),
            Btn("Check Again", () => go("Dashboard"), true));
        var actions = Card(Text("Quick Actions", 18, true), Row(
            Btn("Open Mods Folder", Directory.Exists(FiveMMods) ? () => Open(FiveMMods, status) : null),
            Btn("Open Scripts Folder (soon)", null),
            Btn("Open Sounds Folder (soon)", null),
            Btn("Open Downloads", () => go("Downloads")),
            Btn("Launch FiveM", found ? () => Open(FiveMExe, status) : null, true),
            Btn("Check Updates (soon)", null)), status);
        return Stack(banner, game, actions);
    }

    static Control Settings()
    {
        var host = new ContentControl();
        var note = Text("");
        void Render()
        {
            var buttons = new Control[Theme.All.Length];
            for (var i = 0; i < buttons.Length; i++)
            {
                var name = Theme.All[i].Name;
                var on = name == Theme.Current;
                var b = Btn(on ? "✓ " + name : name, () =>
                {
                    Theme.Apply(name);
                    note.Text = Theme.Save() ? "" : "Theme applied, but it couldn't be saved.";
                    Render();
                });
                b.BorderThickness = new Thickness(0, 0, 0, 4);
                b.BorderBrush = new SolidColorBrush(Color.Parse(Theme.All[i].Accent));
                buttons[i] = b;
            }
            host.Content = Row(buttons);
        }
        Render();
        return Stack(Text("Settings", 28, true), Card(Text("Themes", 18, true), host, note),
            Card(Text("Other settings", 18, true), Text("Coming soon.")));
    }

    static Control SystemData()
    {
        var status = Text("");
        return Stack(Text("System Data", 28, true), Card(
            Text("Backups and restore aren't built yet.", 18, true),
            Text("This version does not change any game files."),
            Text(Theme.DataFolder),
            Btn("Open Data Folder", () =>
            {
                try { Directory.CreateDirectory(Theme.DataFolder); Open(Theme.DataFolder, status); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { status.Text = e.Message; }
            }, true), status));
    }
}
