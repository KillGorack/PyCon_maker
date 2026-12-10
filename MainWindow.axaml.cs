using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using IconLibrary.Core;
using IconLibrary.Views;

namespace IconLibrary;

public partial class MainWindow : Window
{
    readonly Settings _settings;
    readonly string? _snapshot;          // --snapshot <file.png>: render the window once and exit (no settings saved)
    Library? _library;
    string? _currentLibrary;             // null = all icons
    bool _loading;
    readonly DispatcherTimer _noteTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public MainWindow() : this([]) { }

    public MainWindow(string[] args)
    {
        InitializeComponent();
        _settings = Settings.Load();
        string? libArg = Arg(args, "--library");
        _snapshot = Arg(args, "--snapshot");
        if (_snapshot != null) _settings = new Settings();
        if (libArg != null) _settings.LibraryPath = Path.GetFullPath(libArg);

        ApplyTheme();
        ShowCustomizer();
        _noteTimer.Tick += (_, _) => { _noteTimer.Stop(); NoteText.Text = ""; };

        ScanButton.Click += async (_, _) => await ScanAsync();
        FolderButton.Click += async (_, _) => await PickLibraryAsync();
        ThemeButton.Click += (_, _) => { _settings.Dark = !_settings.Dark; ApplyTheme(); };
        ResetButton.Click += (_, _) => { _settings.ResetCustomizer(); ShowCustomizer(); };
        LibraryList.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            _currentLibrary = (LibraryList.SelectedItem as ListBoxItem)?.Tag as string;
            Refresh();
        };
        SearchBox.TextChanged += (_, _) => Refresh();
        GridScroll.ScrollChanged += (_, _) => Icons.InvalidateVisual();
        Icons.SelectionChanged += ShowSelection;

        ColorBox.TextChanged += (_, _) =>
        {
            if (_loading) return;
            string t = (ColorBox.Text ?? "").Trim();
            if (t != "" && !t.StartsWith('#')) t = "#" + t;
            if (t != "" && !Color.TryParse(t, out _)) return;     // keep the last good color while typing
            _settings.Color = t;
            ApplyStyle();
        };
        StrokeSlider.ValueChanged += (_, e) => { if (!_loading) { _settings.StrokeWidth = e.NewValue; ApplyStyle(); } };
        SizeSlider.ValueChanged += (_, e) => { if (!_loading) { _settings.Size = e.NewValue; ApplyStyle(); } };
        NonScalingSwitch.IsCheckedChanged += (_, _) => { if (!_loading) { _settings.NonScaling = NonScalingSwitch.IsChecked == true; ApplyStyle(); } };

        SvgButton.Click += async (_, _) => await ExportAsync(png: false);
        PngButton.Click += async (_, _) => await ExportAsync(png: true);

        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F5), Command = new Command(async () => await ScanAsync()) });
        Opened += async (_, _) => await StartAsync();
        Closing += (_, _) => { if (_snapshot == null) _settings.Save(); };
    }

    static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    // ---------------------------------------------------------------- library

    async Task StartAsync()
    {
        string path = _settings.LibraryPath;
        if (!Directory.Exists(path)) path = FindLibraryFolder() ?? "";
        if (path == "") { await PickLibraryAsync(); return; }
        await OpenLibraryAsync(path);
        if (_snapshot != null) await SnapshotAsync(_snapshot);
    }

    /// <summary>A "library" folder next to the app or above it (a checkout of the repo).</summary>
    static string? FindLibraryFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var lib = Path.Combine(dir.FullName, "library");
            if (Directory.Exists(lib)) return lib;
        }
        return null;
    }

    async Task PickLibraryAsync()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Library folder" });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path != null) await OpenLibraryAsync(path);
    }

    async Task OpenLibraryAsync(string path)
    {
        _settings.LibraryPath = path;
        _library = new Library(path);
        _currentLibrary = null;
        Title = $"Icon Library: {path}";
        await ScanAsync();
    }

    async Task ScanAsync()
    {
        if (_library == null) return;
        Note("Scanning...", sticky: true);
        var lib = _library;
        var result = await Task.Run(lib.Scan);
        ShowLibraries();
        Refresh();
        if (result.Skipped.Count == 0)
        {
            ToolTip.SetTip(NoteText, null);
            Note($"{result.Icons} icons");
        }
        else
        {
            ToolTip.SetTip(NoteText, string.Join("\n", result.Skipped));
            Note($"{result.Icons} icons, {result.Skipped.Count} skipped", sticky: true);
        }
    }

    void ShowLibraries()
    {
        var libs = _library!.Libraries();
        if (_currentLibrary != null && !libs.Any(l => l.Name == _currentLibrary)) _currentLibrary = null;
        var rows = new List<ListBoxItem> { Row("All icons", libs.Sum(l => l.Count), null) };
        rows.AddRange(libs.Select(l => Row(l.Name, l.Count, l.Name)));
        _loading = true;
        LibraryList.ItemsSource = rows;
        LibraryList.SelectedItem = rows.First(r => (string?)r.Tag == _currentLibrary);
        _loading = false;
    }

    static ListBoxItem Row(string label, int count, string? library)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis });
        var n = new TextBlock { Text = count.ToString(), Margin = new Thickness(6, 0, 0, 0) };
        n.Classes.Add("muted");
        Grid.SetColumn(n, 1);
        grid.Children.Add(n);
        return new ListBoxItem { Content = grid, Tag = library };
    }

    void Refresh()
    {
        if (_library == null) return;
        Icons.SetItems(_library.Query(_currentLibrary, SearchBox.Text ?? ""));
        GridScroll.Offset = default;
    }

    // ---------------------------------------------------------------- customizer

    void ShowCustomizer()
    {
        _loading = true;
        ColorBox.Text = _settings.Color;
        StrokeSlider.Value = _settings.StrokeWidth;
        SizeSlider.Value = _settings.Size;
        NonScalingSwitch.IsChecked = _settings.NonScaling;
        _loading = false;
        ApplyStyle();
    }

    void ApplyStyle()
    {
        var style = Views.Style.From(_settings);
        StrokeValue.Text = $"{PathData.Fmt(style.StrokeWidth)}px";
        SizeValue.Text = $"{PathData.Fmt(style.Size)}px";
        if (style.Color is { } c) Swatch.Background = new SolidColorBrush(c);
        else Swatch[!Border.BackgroundProperty] = this.GetResourceObservable("TextStrongBrush").ToBinding();
        Icons.SetStyle(style);
    }

    void ApplyTheme()
    {
        RequestedThemeVariant = _settings.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        ThemeIcon.Icon = _settings.Dark ? "sun" : "moon";
        Icons.InvalidateVisual();
    }

    // ---------------------------------------------------------------- export

    void ShowSelection()
    {
        int n = Icons.Selected.Count;
        ExportSection.IsVisible = n > 0;
        SelectedCount.Text = n == 1 ? Icons.Selected.First().Name : $"{n} icons";
    }

    async Task ExportAsync(bool png)
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = png ? "Export PNG to" : "Export SVG to" });
        var folder = picked.FirstOrDefault()?.TryGetLocalPath();
        if (folder != null) ExportTo(folder, png);
    }

    void ExportTo(string folder, bool png)
    {
        var style = Views.Style.From(_settings);
        var used = new HashSet<string>();
        foreach (var item in Icons.Selected.OrderBy(i => i.Library).ThenBy(i => i.Name))
        {
            string name = used.Add(item.Name) ? item.Name : $"{item.Library}-{item.Name}";   // same name in two libraries
            string file = Path.Combine(folder, name + (png ? ".png" : ".svg"));
            if (png) IconDraw.Png(item, style, file);
            else File.WriteAllText(file, IconDraw.Svg(item, style));
        }
        Note($"Exported {Icons.Selected.Count} {(png ? "PNG" : "SVG")}");
    }

    // ---------------------------------------------------------------- note, snapshot

    void Note(string text, bool sticky = false)
    {
        NoteText.Text = text;
        _noteTimer.Stop();
        if (!sticky) _noteTimer.Start();
    }

    async Task SnapshotAsync(string file)
    {
        await Task.Delay(500);
        var px = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
        using var bmp = new RenderTargetBitmap(px, new Vector(96, 96));
        bmp.Render(this);
        bmp.Save(file);
        Close();
    }

    sealed class Command(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }
}
