using System;
using System.IO;
using Avalonia;
using Avalonia.Media;

namespace Nexora;

public static class Theme
{
    // name, accent, background, sidebar, card
    public static readonly (string Name, string Accent, string Bg, string Side, string Card)[] All =
    {
        ("Blue",   "#2674F9", "#080D18", "#0C1425", "#111D32"),
        ("Purple", "#813BFF", "#0C0818", "#120C25", "#1B1234"),
        ("Green",  "#1DAA5A", "#07110C", "#0A1A12", "#10271B"),
        ("Red",    "#D92B45", "#140709", "#1D0B0F", "#2C1117"),
        ("Gold",   "#B98A18", "#110E07", "#1A150A", "#28200F"),
        ("Cyan",   "#1495B8", "#061114", "#091A1F", "#0F2830"),
    };

    public static readonly SolidColorBrush Accent = new(), Bg = new(), Side = new(), Card = new();
    public static readonly LinearGradientBrush Banner = new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, 1) }
    };

    public static string Current { get; private set; } = "Blue";
    public static readonly string DataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexora");
    static string SaveFile => Path.Combine(DataFolder, "theme.txt");

    public static void Load()
    {
        var name = "Blue";
        try { if (File.Exists(SaveFile)) name = File.ReadAllText(SaveFile).Trim(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Apply(name);
    }

    public static void Apply(string name)
    {
        var t = Array.Find(All, x => x.Name == name);
        if (t.Name is null) t = All[0];
        Current = t.Name;
        Accent.Color = Color.Parse(t.Accent);
        Bg.Color = Color.Parse(t.Bg);
        Side.Color = Color.Parse(t.Side);
        Card.Color = Color.Parse(t.Card);
        Banner.GradientStops[0].Color = Card.Color;
        Banner.GradientStops[1].Color = Accent.Color;
    }

    public static bool Save()
    {
        try { Directory.CreateDirectory(DataFolder); File.WriteAllText(SaveFile, Current); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
