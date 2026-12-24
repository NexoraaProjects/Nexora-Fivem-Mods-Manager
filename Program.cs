using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using System.Net;
using System.Net.Http;
using System.Threading;
using Forms = System.Windows.Forms;
using VB = Microsoft.VisualBasic.FileIO;

public class App : Application
{
    [STAThread] public static void Main(string[] a) => AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(a);
    public override void Initialize() { Styles.Add(new FluentTheme()); RequestedThemeVariant = ThemeVariant.Dark; }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d) d.MainWindow = new Shell();
        base.OnFrameworkInitializationCompleted();
    }
}

public class Item { public string Source { get; set; } public string Dest { get; set; } public string Hash { get; set; } public bool HadOriginal { get; set; } }
public class Mod { public string Id { get; set; } public string Name { get; set; } public string Kind { get; set; } public bool Enabled { get; set; } public bool Pending { get; set; } public DateTime Added { get; set; } public List<Item> Items { get; set; } = new(); }
public class Download { public string Url { get; set; } public string File { get; set; } public string Kind { get; set; } public string Status { get; set; } public long Done { get; set; } public long Total { get; set; } public DateTime Added { get; set; } }
public class State
{
    public List<Download> Downloads { get; set; } = new(); public Dictionary<string, List<string>> Profiles { get; set; } = new();
    public string FiveM { get; set; } = ""; public string Gta { get; set; } = ""; public string Accent { get; set; } = "Blue";
    public List<Mod> Mods { get; set; } = new(); public List<string> Activity { get; set; } = new();
}

// File engine: no UI in here
public static class Engine
{
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexora");
    static readonly string Db = Path.Combine(Root, "state.json");
    public static State S;
    public static void Load()
    {
        Directory.CreateDirectory(Root);
        foreach (var f in new[] { Db, Db + ".bak" })
            try { if (File.Exists(f)) { S = JsonSerializer.Deserialize<State>(File.ReadAllText(f)); return; } } catch (Exception) { }
        if (File.Exists(Db)) File.Copy(Db, Db + ".damaged", true);
        S = new State();
    }
    public static void Save()
    {
        lock (Db)
        {
        File.WriteAllText(Db + ".tmp", JsonSerializer.Serialize(S));
        if (File.Exists(Db)) File.Replace(Db + ".tmp", Db, Db + ".bak"); else File.Move(Db + ".tmp", Db);
        }
    }
    public static void Log(string m) { S.Activity.Insert(0, $"{DateTime.Now:g}  {m}"); Save(); }
    public static bool GameRunning() => Process.GetProcesses().Any(p => new[] { "FiveM", "GTA5", "PlayGTAV" }.Any(n => p.ProcessName.StartsWith(n, StringComparison.OrdinalIgnoreCase)));
    static void RequireClosed() { if (GameRunning()) throw new Exception("Close FiveM and GTA V first."); }
    public static bool Inside(string path, string root) => root != "" && (Path.GetFullPath(path) + "\\").StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    public static string Sha(string f) { using var x = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(x)); }
    static void SafeCopy(string from, string to) { Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(from, to + ".nxtmp", true); File.Move(to + ".nxtmp", to, true); }
    static string Backup(Mod m, int n) => Path.Combine(Root, "Backups", m.Id, n.ToString());

    // null = no scanner, true = clean, false = threat or failed scan
    public static bool? Scan(string path)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
        if (!File.Exists(exe)) return null;
        var i = new ProcessStartInfo(exe) { CreateNoWindow = true, UseShellExecute = false };
        foreach (var a in new[] { "-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation" }) i.ArgumentList.Add(a);
        using var p = Process.Start(i); p.WaitForExit();
        return p.ExitCode == 0;
    }

    public static string Stage(string source, string id)
    {
        var store = Path.Combine(Root, "Library", id); Directory.CreateDirectory(store);
        if (Directory.Exists(source))
            foreach (var f in Directory.GetFiles(source, "*", SearchOption.AllDirectories)) SafeCopy(f, Path.Combine(store, Path.GetRelativePath(source, f)));
        else if (source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using (var z = ZipFile.OpenRead(source))
                if (z.Entries.Sum(e => e.Length) > 4L * 1024 * 1024 * 1024) throw new Exception("Archive unpacks to more than 4 GB.");
            ZipFile.ExtractToDirectory(source, store);   // rejects paths that escape the folder
        }
        else throw new Exception("Only .zip files and folders can be imported.");
        return store;
    }

    public static void Enable(Mod m)
    {
        RequireClosed();
        var other = S.Mods.FirstOrDefault(o => o != m && (o.Enabled || o.Pending) && o.Items.Any(a => m.Items.Any(b => a.Dest.Equals(b.Dest, StringComparison.OrdinalIgnoreCase))));
        if (other != null) throw new Exception($"Uses the same file as {other.Name}. Disable that one first.");
        for (int n = 0; n < m.Items.Count; n++)
        {
            var i = m.Items[n];
            i.HadOriginal = File.Exists(i.Dest);
            if (i.HadOriginal) SafeCopy(i.Dest, Backup(m, n));
        }
        m.Pending = true; Save();   // journal before touching game files
        try { foreach (var i in m.Items) SafeCopy(i.Source, i.Dest); }
        catch { Disable(m); throw; }
        m.Enabled = true; m.Pending = false; Log("Enabled " + m.Name);
    }

    public static void Disable(Mod m)
    {
        RequireClosed();
        for (int n = 0; n < m.Items.Count; n++)
        {
            var i = m.Items[n];
            if (File.Exists(i.Dest) && Sha(i.Dest) != i.Hash) continue;   // changed elsewhere: leave it
            if (i.HadOriginal) SafeCopy(Backup(m, n), i.Dest); else if (File.Exists(i.Dest)) File.Delete(i.Dest);
        }
        m.Enabled = false; m.Pending = false; Log("Disabled " + m.Name);
    }
}

public class Shell : Window
{
    static readonly Dictionary<string, string> Accents = new() { ["Blue"] = "#2674F8", ["Purple"] = "#813BFF", ["Green"] = "#19A55E", ["Red"] = "#D92D50", ["Gold"] = "#B8860B", ["Cyan"] = "#0E93B5" };
    static State S => Engine.S;
    static IBrush Hex(string h) => Brush.Parse(h);
    IBrush Accent => Hex(Accents.GetValueOrDefault(S.Accent, "#2674F8"));
    string page = "Dashboard", tab = "Downloaded"; bool busy; StackPanel body;
    static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };
    readonly Dictionary<Download, CancellationTokenSource> active = new();
    readonly List<Action> tickers = new(); readonly Forms.NotifyIcon tray = new();

    public Shell()
    {
        Engine.Load();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (S.FiveM == "" && Directory.Exists(Path.Combine(local, "FiveM", "FiveM.app"))) S.FiveM = Path.Combine(local, "FiveM", "FiveM.app");
        if (S.Gta == "") S.Gta = new[] { @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto V", @"C:\Program Files\Rockstar Games\Grand Theft Auto V", @"C:\Program Files\Epic Games\GTAV" }.FirstOrDefault(d => File.Exists(Path.Combine(d, "GTA5.exe"))) ?? "";
        Engine.Save();
        Title = "NEXORA - FiveM Mods Manager"; Width = 1100; Height = 700; MinWidth = 850; MinHeight = 550;
        Background = Hex("#080D18"); Foreground = Hex("#F4F7FF");
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Nexora/nexora.ico")));
        ExtendClientAreaToDecorationsHint = true; ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome; ExtendClientAreaTitleBarHeightHint = -1;
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, (o, e) => { var p = e.Data.GetFiles()?.FirstOrDefault()?.TryGetLocalPath(); if (p != null && page is "Mods" or "Scripts" or "Sounds") Run(() => Import(p, page)); });
        Opened += (o, e) => Run(async () => { foreach (var m in S.Mods.Where(x => x.Pending).ToList()) if (await Ask(m.Name + " was interrupted. Roll it back now?")) Engine.Disable(m); });
        foreach (var d in S.Downloads.Where(x => x.Status == "Downloading")) d.Status = "Paused";
        tray.Icon = new System.Drawing.Icon(AssetLoader.Open(new Uri("avares://Nexora/nexora.ico"))); tray.Text = "NEXORA"; tray.Visible = true;
        Closed += (o, e) => { Engine.Save(); tray.Dispose(); };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (o, e) => { foreach (var t in tickers) t(); }; timer.Start();
        Build();
    }

    async void Fetch(Download d)
    {
        if (active.ContainsKey(d)) return;
        var cts = active[d] = new CancellationTokenSource();
        var part = d.File + ".part";
        try
        {
            d.Status = "Downloading"; Engine.Save(); Build();
            Directory.CreateDirectory(Path.GetDirectoryName(d.File));
            var have = File.Exists(part) ? new FileInfo(part).Length : 0;
            using var req = new HttpRequestMessage(HttpMethod.Get, d.Url);
            if (have > 0) req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(have, null);
            using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            res.EnsureSuccessStatusCode();
            if (res.Content.Headers.ContentType?.MediaType == "text/html") throw new Exception("That is a web page, not a file. Download it in your browser, then import it.");
            var resume = res.StatusCode == HttpStatusCode.PartialContent;
            d.Done = resume ? have : 0; d.Total = d.Done + (res.Content.Headers.ContentLength ?? 0);
            using (var input = await res.Content.ReadAsStreamAsync(cts.Token))
            using (var output = new FileStream(part, resume ? FileMode.Append : FileMode.Create))
            {
                var buffer = new byte[81920]; int n;
                while ((n = await input.ReadAsync(buffer, cts.Token)) > 0) { await output.WriteAsync(buffer.AsMemory(0, n), cts.Token); d.Done += n; }
            }
            if (d.Total > d.Done) throw new Exception("Connection ended early. Press Retry.");
            File.Move(part, d.File, true);
            d.Status = "Scanning"; Build();
            var scan = await Task.Run(() => Engine.Scan(d.File));
            d.Status = scan == false ? "Failed: Defender threat or scan error" : scan == null ? "Complete (not scanned)" : "Complete";
        }
        catch (OperationCanceledException) { d.Status = "Paused"; }
        catch (Exception ex) { d.Status = "Failed: " + ex.Message; }
        active.Remove(d); Engine.Log($"{Path.GetFileName(d.File)}: {d.Status}");
        if (d.Status != "Paused") tray.ShowBalloonTip(5000, "NEXORA", Path.GetFileName(d.File) + " - " + d.Status, Forms.ToolTipIcon.Info);
        Build();
    }

    void AddUrl(string url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https")) { Run(() => Ask("Paste a full http or https link.", false)); return; }
        var file = Path.GetFileName(Uri.UnescapeDataString(u.AbsolutePath));
        if (!Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase)) { Run(() => Ask("Use a direct link ending in .zip. For other pages, download in your browser and import.", false)); return; }
        var d = new Download { Url = u.AbsoluteUri, File = Path.Combine(Engine.Root, "Downloads", Guid.NewGuid().ToString("N")[..8], file), Kind = page == "Downloads" ? "Mods" : page, Added = DateTime.Now };
        S.Downloads.Insert(0, d); Fetch(d);
    }

    void DownloadList(Func<Download, bool> show)
    {
        var url = new TextBox { Watermark = "Direct download link" };
        Add(url, Row(Btn("Download", () => AddUrl(url.Text))));
        foreach (var d in S.Downloads.Where(show).ToList())
        {
            var info = Text(""); var bar = new ProgressBar { Maximum = 100, Foreground = Accent };
            long last = d.Done;
            void Tick()
            {
                var speed = Math.Max(0, d.Done - last) * 2; last = d.Done;
                bar.Value = d.Total > 0 ? d.Done * 100.0 / d.Total : 0;
                info.Text = $"{d.Status} · {d.Done / 1048576.0:0.0} / {d.Total / 1048576.0:0.0} MB" + (d.Status == "Downloading" && speed > 0 ? $" · {speed / 1048576.0:0.0} MB/s · {(d.Total - d.Done) / speed}s left" : "");
            }
            Tick(); tickers.Add(Tick);
            var buttons = Row();
            if (active.TryGetValue(d, out var cts)) buttons.Children.Add(Btn("Pause", cts.Cancel));
            else if (!d.Status.StartsWith("Complete")) buttons.Children.Add(Btn("Resume / Retry", () => Fetch(d)));
            else if (File.Exists(d.File)) buttons.Children.Add(Btn("Install", () => Run(() => Import(d.File, d.Kind))));
            else buttons.Children.Add(Text("Missing file"));
            if (!active.ContainsKey(d)) buttons.Children.Add(Btn("Remove from history", () => { S.Downloads.Remove(d); Engine.Save(); Build(); }, false));
            Add(Text(Path.GetFileName(d.File) + "  (" + d.Kind + ")", 17), info, bar, buttons);
        }
    }

    void Clean(string dir, bool keepGame) => Run(async () =>
    {
        if (Engine.GameRunning()) throw new Exception("Close FiveM and GTA V first.");
        if (!Directory.Exists(dir) || !await Ask("Send the contents of this folder to the Recycle Bin?\n" + dir)) return;
        foreach (var e in Directory.GetFileSystemEntries(dir))
        {
            if (keepGame && Path.GetFileName(e).Equals("game", StringComparison.OrdinalIgnoreCase)) continue;
            if (Directory.Exists(e)) VB.FileSystem.DeleteDirectory(e, VB.UIOption.OnlyErrorDialogs, VB.RecycleOption.SendToRecycleBin);
            else VB.FileSystem.DeleteFile(e, VB.UIOption.OnlyErrorDialogs, VB.RecycleOption.SendToRecycleBin);
        }
        Engine.Log("Cleaned " + dir);
    });

    static void Switch(List<string> wanted)
    {
        foreach (var m in S.Mods.Where(m => m.Enabled && !wanted.Contains(m.Id)).ToList()) Engine.Disable(m);
        foreach (var m in S.Mods.Where(m => !m.Enabled && wanted.Contains(m.Id)).ToList()) Engine.Enable(m);
    }

    Button Btn(string text, Action click, bool primary = true)
    {
        var b = new Button { Content = text, Background = primary ? Accent : Hex("#15233B"), Foreground = Brushes.White, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8), Margin = new Thickness(4) };
        b.Click += (o, e) => click();
        return b;
    }
    static TextBlock Text(string t, double size = 14) => new() { Text = t, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6) };
    static Border Card(Control child) => new() { Background = Hex("#111D32"), BorderBrush = Hex("#253550"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 12), Child = child };
    static StackPanel Stack(params Control[] c) { var p = new StackPanel(); p.Children.AddRange(c); return p; }
    static WrapPanel Row(params Control[] c) { var p = new WrapPanel(); p.Children.AddRange(c); return p; }

    // one operation at a time; errors are shown, never swallowed
    async void Run(Func<Task> work)
    {
        if (busy) return;
        busy = true;
        try { await work(); }
        catch (Exception ex) { Engine.Log("Error: " + ex.Message); await Ask(ex.Message, false); }
        finally { busy = false; Build(); }
    }

    async Task<bool> Ask(string message, bool choice = true)
    {
        var w = new Window { Width = 520, SizeToContent = SizeToContent.Height, Background = Hex("#111D32"), SystemDecorations = SystemDecorations.None, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var buttons = choice ? Row(Btn("Cancel", () => w.Close(false), false), Btn("Confirm", () => w.Close(true))) : Row(Btn("OK", () => w.Close(false)));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        w.Content = new Border { BorderBrush = Accent, BorderThickness = new Thickness(1), Padding = new Thickness(16), Child = Stack(Text("NEXORA", 18), new ScrollViewer { MaxHeight = 350, Content = Text(message) }, buttons) };
        return await w.ShowDialog<bool>(this);
    }

    async Task<string> PickFolder(string title)
    {
        var r = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return r.FirstOrDefault()?.TryGetLocalPath();
    }

    async Task Import(string source, string kind)
    {
        var id = Guid.NewGuid().ToString("N");
        var added = false;
        var staging = Path.Combine(Engine.Root, "Library", id);
        try
        {
            var store = await Task.Run(() => Engine.Stage(source, id));
            var scan = await Task.Run(() => Engine.Scan(store));
            if (scan == false) throw new Exception("Microsoft Defender reported a threat or could not finish the scan. Import cancelled.");
            if (scan == null && !await Ask("Defender was not found, so these files are NOT scanned. Continue?")) return;
            var scripts = kind == "Scripts";
            if (scripts && !File.Exists(Path.Combine(S.Gta, "GTA5.exe"))) throw new Exception("Set your GTA V Legacy folder in Settings first.");
            var target = scripts ? S.Gta : await PickFolder("Destination folder (follow the mod's instructions)");
            if (target == null) return;
            if (!Engine.Inside(target, S.FiveM) && !Engine.Inside(target, S.Gta)) throw new Exception("Choose a folder inside FiveM.app or GTA V. Check the paths in Settings.");
            var rpfOnly = S.FiveM != "" && Engine.Inside(target, Path.Combine(S.FiveM, "mods"));
            var m = new Mod { Id = id, Name = Path.GetFileNameWithoutExtension(source.TrimEnd('\\')), Kind = kind, Added = DateTime.Now };
            foreach (var f in Directory.GetFiles(store, "*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(f).ToLower();
                if (ext is ".txt" or ".md" or ".jpg" or ".png" or ".url" or ".exe" or ".bat" or ".cmd" or ".ps1") continue;
                if (rpfOnly && ext != ".rpf") continue;
                m.Items.Add(new Item { Source = f, Dest = Path.Combine(target, rpfOnly ? Path.GetFileName(f) : scripts ? ScriptPath(store, f) : Path.GetRelativePath(store, f)), Hash = await Task.Run(() => Engine.Sha(f)) });
            }
            if (m.Items.Count == 0) throw new Exception("Nothing installable here. Read the mod's instructions.");
            if (m.Items.GroupBy(i => i.Dest.ToLower()).Any(g => g.Count() > 1)) throw new Exception("Several versions of one file. Import only the version you want.");
            var list = string.Join("\n", m.Items.Select(i => (File.Exists(i.Dest) ? "REPLACES (backed up): " : "NEW: ") + i.Dest));
            if (!await Ask("Install these files? DLL and ASI files can run code, so only use trusted sources.\n\n" + list)) return;
            S.Mods.Add(m); added = true; Engine.Save();
            await Task.Run(() => Engine.Enable(m));
        }
        finally { if (!added && Directory.Exists(staging)) Directory.Delete(staging, true); }
    }

    // where a GTA V script file goes, relative to the game folder
    static string ScriptPath(string store, string file)
    {
        var parts = Path.GetRelativePath(store, file).Split(Path.DirectorySeparatorChar).ToList();
        var at = parts.FindIndex(p => p.Equals("scripts", StringComparison.OrdinalIgnoreCase));
        if (at >= 0 && at < parts.Count - 1) return Path.Combine(parts.Skip(at).ToArray());
        // drop a single wrapper folder such as "MyScript-1.2"
        if (parts.Count > 1 && Directory.GetFiles(store).Length == 0 && Directory.GetDirectories(store).Length == 1) parts.RemoveAt(0);
        var name = parts[^1].ToLower();
        var stem = Path.GetFileNameWithoutExtension(name);
        var besideAsi = name.EndsWith(".ini") && File.Exists(Path.ChangeExtension(file, ".asi"));
        if (name.EndsWith(".asi") || besideAsi || name is "dinput8.dll" or "scripthookv.dll" || stem.StartsWith("scripthookvdotnet"))
            return parts[^1];
        return Path.Combine("scripts", Path.Combine(parts.ToArray()));
    }

    void Open(string dir)
    {
        Run(async () =>
        {
            if (!Directory.Exists(dir)) await Ask("Folder not found. Check the game paths in Settings.", false);
            else Process.Start("explorer.exe", "\"" + dir + "\"");
        });
    }

    void Build()
    {
        var title = new DockPanel { Height = 36, Background = Hex("#0C1425") };
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(controls, Dock.Right);
        foreach (var (label, act) in new (string, Action)[] { ("—", () => WindowState = WindowState.Minimized), ("□", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), ("✕", Close) })
        {
            var b = Btn(label, act, false); b.Margin = new Thickness(0); b.Width = 46; b.Height = 36; b.CornerRadius = default; b.Background = Brushes.Transparent; controls.Children.Add(b);
        }
        title.Children.Add(controls);
        var name = Text("NEXORA - FiveM Mods Manager"); name.VerticalAlignment = VerticalAlignment.Center; title.Children.Add(name);
        title.PointerPressed += (o, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };

        var side = Stack(new Image { Source = new Bitmap(AssetLoader.Open(new Uri("avares://Nexora/logo.png"))), Width = 80, Height = 80, Margin = new Thickness(12) });
        foreach (var p in new[] { "Dashboard", "Mods", "Scripts", "Sounds", "Downloads", "Cleaner", "Profiles", "Settings", "System Data", "About" })
        {
            var b = Btn(p, () => { page = p; Build(); }, p == page);
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.Margin = new Thickness(10, 3); side.Children.Add(b);
        }
        var sideBox = new Border { Width = 190, Background = Hex("#0C1425"), Child = side };

        tickers.Clear();
        body = new StackPanel { Margin = new Thickness(24) };
        Page();
        var root = new DockPanel();
        DockPanel.SetDock(title, Dock.Top); DockPanel.SetDock(sideBox, Dock.Left);
        root.Children.Add(title); root.Children.Add(sideBox); root.Children.Add(new ScrollViewer { Content = body });
        Resources["ButtonBackgroundPointerOver"] = Accent; Resources["ButtonForegroundPointerOver"] = Brushes.White;
        Resources["ButtonBackgroundPressed"] = Accent; Resources["ButtonForegroundPressed"] = Brushes.White;
        Content = root;
    }

    void Add(params Control[] c) => body.Children.Add(Card(Stack(c)));

    void Page()
    {
        if (page == "Dashboard")
        {
            body.Children.Add(new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(28), Margin = new Thickness(0, 0, 0, 14), Background = Accent, Child = Stack(Text("Welcome to"), Text("NEXORA", 42), Text("Manage your mods, scripts and sounds with ease.")) });
            var ready = Directory.Exists(S.FiveM);
            Add(Text(ready ? "✔ FiveM detected" : "FiveM not found. Set its folder in Settings.", 18), Text("GTA V Legacy: " + (File.Exists(Path.Combine(S.Gta, "GTA5.exe")) ? "detected" : "not found")), Text(Engine.GameRunning() ? "Game is running: file changes are blocked." : "Game is closed."), Row(Btn("Check again", Build)));
            Add(Text($"Mods: {S.Mods.Count(m => m.Kind == "Mods")}     Scripts: {S.Mods.Count(m => m.Kind == "Scripts")}     Sounds: {S.Mods.Count(m => m.Kind == "Sounds")}", 20));
            Add(Text("Quick actions", 18), Row(Btn("Open Mods Folder", () => Open(Path.Combine(S.FiveM, "mods"))), Btn("Open Scripts Folder", () => Open(Path.Combine(S.Gta, "scripts"))), Btn("Open Sounds Folder", () => Open(Path.Combine(S.Gta, "x64", "audio"))),
                Btn("Launch FiveM", () => Run(async () => { var exe = Path.Combine(Path.GetDirectoryName(S.FiveM) ?? "", "FiveM.exe"); if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); else await Ask("FiveM.exe not found.", false); }))));
            Add(Text("Recent activity", 18), Text(S.Activity.Count == 0 ? "Nothing yet." : string.Join("\n", S.Activity.Take(8))));
        }
        else if (page is "Mods" or "Scripts" or "Sounds")
        {
            body.Children.Add(Row(new[] { "Discover", "Downloaded", "Downloading" }.Select(t => (Control)Btn(t, () => { tab = t; Build(); }, t == tab)).ToArray()));
            if (tab == "Discover") { var soon = Text("SOON", 56); soon.HorizontalAlignment = HorizontalAlignment.Center; soon.Margin = new Thickness(0, 180); body.Children.Add(soon); return; }
            if (tab == "Downloading") { DownloadList(d => d.Kind == page && !d.Status.StartsWith("Complete")); return; }
            Add(Text("Drop a .zip or folder here, or browse."), Row(
                Btn("Import .zip", () => Run(async () => { var r = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = new[] { new FilePickerFileType("Zip archive") { Patterns = new[] { "*.zip" } } } }); var p = r.FirstOrDefault()?.TryGetLocalPath(); if (p != null) await Import(p, page); })),
                Btn("Import folder", () => Run(async () => { var p = await PickFolder("Folder to import"); if (p != null) await Import(p, page); }))));
            Library(S.Mods.Where(m => m.Kind == page));
        }
        else if (page == "Downloads") DownloadList(d => true);
        else if (page == "Cleaner")
        {
            foreach (var rel in new[] { @"data\cache", @"data\server-cache", @"data\server-cache-priv", "logs", "crashes" })
            {
                var dir = Path.Combine(S.FiveM, rel);
                var mb = S.FiveM != "" && Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1048576 : 0;
                Add(Text($"{rel}: {mb} MB"), Row(Btn("Clean", () => { if (S.FiveM != "") Clean(dir, rel == @"data\cache"); })));
            }
        }
        else if (page == "Profiles")
        {
            var name = new TextBox { Watermark = "Profile name" };
            Add(Text("Save which mods are enabled right now"), name, Row(Btn("Save profile", () => { if (string.IsNullOrWhiteSpace(name.Text)) return; S.Profiles[name.Text.Trim()] = S.Mods.Where(m => m.Enabled).Select(m => m.Id).ToList(); Engine.Save(); Build(); })));
            foreach (var p in S.Profiles.ToList())
                Add(Text($"{p.Key}: {p.Value.Count} mod(s)", 18), Row(Btn("Apply", () => Run(async () =>
                {
                    if (!await Ask($"Switch to {p.Key}?")) return;
                    var before = S.Mods.Where(m => m.Enabled).Select(m => m.Id).ToList();
                    await Task.Run(() => { try { Switch(p.Value); } catch { Switch(before); throw; } });
                    Engine.Log("Applied profile " + p.Key);
                })), Btn("Delete", () => Run(async () => { if (await Ask($"Delete profile {p.Key}?")) { S.Profiles.Remove(p.Key); Engine.Save(); } }), false)));
        }
        else if (page == "Settings")
        {
            Add(Text("Menu color: " + S.Accent, 18), Row(Accents.Select(a => { var b = Btn(a.Key, () => { S.Accent = a.Key; Engine.Save(); Build(); }); b.Background = Hex(a.Value); return (Control)b; }).ToArray()));
            Add(Text("FiveM.app: " + S.FiveM), Row(Btn("Browse", () => Run(async () => { var p = await PickFolder("FiveM.app folder"); if (p == null) return; if (!Directory.Exists(Path.Combine(p, "citizen"))) throw new Exception("That is not FiveM.app."); S.FiveM = p; Engine.Save(); }))));
            Add(Text("GTA V Legacy: " + S.Gta), Row(Btn("Browse", () => Run(async () => { var p = await PickFolder("GTA V Legacy folder"); if (p == null) return; if (!File.Exists(Path.Combine(p, "GTA5.exe"))) throw new Exception("GTA5.exe not found there."); S.Gta = p; Engine.Save(); }))));
        }
        else if (page == "System Data")
        {
            var dir = new DirectoryInfo(Path.Combine(Engine.Root, "Backups"));
            var size = dir.Exists ? dir.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
            Add(Text($"Backups: {size / 1048576} MB\nActive: {S.Mods.Count(m => m.Enabled)}\nDisabled: {S.Mods.Count(m => !m.Enabled)}\nNeeds recovery: {S.Mods.Count(m => m.Pending)}"), Row(Btn("Open data folder", () => Open(Engine.Root))));
        }
        else Add(Text("NEXORA 0.1.0", 22), Text("A mod manager for FiveM and GTA V Legacy. Server Pure Mode may block some mods. Not affiliated with Rockstar Games or Cfx.re."));
    }

    void Library(IEnumerable<Mod> mods)
    {
        foreach (var m in mods.ToList())
            Add(Text(m.Name, 18), Text($"{m.Kind} · {(m.Pending ? "Needs recovery" : m.Enabled ? "Enabled" : "Disabled")} · {m.Items.Count} file(s) · {m.Added:d}"), Row(
                Btn(m.Enabled || m.Pending ? "Disable" : "Enable", () => Run(() => Task.Run(() => { if (m.Enabled || m.Pending) Engine.Disable(m); else Engine.Enable(m); }))),
                Btn("Delete", () => Run(async () =>
                {
                    if (!await Ask($"Delete {m.Name}? Its changes are undone and its library copy removed. Backups are kept.")) return;
                    if (m.Enabled || m.Pending) await Task.Run(() => Engine.Disable(m));
                    S.Mods.Remove(m); Engine.Log("Deleted " + m.Name);
                    var store = Path.Combine(Engine.Root, "Library", m.Id); if (Directory.Exists(store)) Directory.Delete(store, true);
                }), false)));
    }
}
