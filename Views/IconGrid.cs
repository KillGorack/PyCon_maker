using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using IconLibrary.Core;

namespace IconLibrary.Views;

/// <summary>
/// The icon grid, drawn directly (thousands of icons, so no control per icon). Lives in a ScrollViewer
/// and draws only the visible rows. Click selects, Ctrl+click toggles, Shift+click selects a range,
/// Ctrl+A selects all, Esc clears.
/// </summary>
public sealed class IconGrid : Control
{
    const double Gap = 6, Pad = 12;
    List<IconItem> _items = [];
    readonly HashSet<IconItem> _selected = [];
    int _anchor = -1, _hover = -1;
    Style _style = new(null, 2, 24, false);

    public event Action? SelectionChanged;
    public IReadOnlyCollection<IconItem> Selected => _selected;

    public IconGrid()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    public void SetItems(List<IconItem> items)
    {
        _items = items;
        _selected.IntersectWith(items);
        _anchor = _hover = -1;
        ToolTip.SetTip(this, null);
        InvalidateMeasure();
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void SetStyle(Style style)
    {
        _style = style;
        InvalidateMeasure();
        InvalidateVisual();
    }

    double Cell => _style.Size + 2 * Pad;
    int Columns(double width) => Math.Max(1, (int)((width + Gap) / (Cell + Gap)));

    /// <summary>Column step: the spare width is spread over the gaps so the grid fills the row edge to edge.</summary>
    double StepX(int cols) => cols > 1 ? (Bounds.Width - Cell) / (cols - 1) : Cell + Gap;

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? Cell : available.Width;
        int rows = (_items.Count + Columns(w) - 1) / Columns(w);
        return new Size(w, Math.Max(0, rows * (Cell + Gap) - Gap));
    }

    Rect CellRect(int i, int cols) => new((i % cols) * StepX(cols), (i / cols) * (Cell + Gap), Cell, Cell);

    /// <summary>The icon under a point. Each icon owns its cell plus half the gap around it, so there are no dead spots.</summary>
    int IndexAt(Point p)
    {
        int cols = Columns(Bounds.Width);
        double step = StepX(cols), halfGapX = (step - Cell) / 2;
        int c = Math.Clamp((int)Math.Floor((p.X + halfGapX) / step), 0, cols - 1);
        int r = (int)Math.Floor((p.Y + Gap / 2) / (Cell + Gap));
        int i = r * cols + c;
        return p.Y >= 0 && i >= 0 && i < _items.Count ? i : -1;
    }

    public override void Render(DrawingContext ctx)
    {
        var viewer = this.FindAncestorOfType<ScrollViewer>();
        double top = viewer?.Offset.Y ?? 0, bottom = top + (viewer?.Viewport.Height ?? Bounds.Height);
        int cols = Columns(Bounds.Width);
        int first = Math.Max(0, (int)(top / (Cell + Gap)) * cols);
        int last = Math.Min(_items.Count, ((int)(bottom / (Cell + Gap)) + 1) * cols);

        // Avalonia only hit-tests where something is painted: an invisible background makes every point clickable.
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, top, Bounds.Width, bottom - top));

        var fg = Brush("TextStrongBrush").Color;
        var color = _style.Color ?? fg;
        var selected = Brush("ButtonBrush");
        var hover = Brush("HoverBrush");
        for (int i = first; i < last; i++)
        {
            var rect = CellRect(i, cols);
            if (_selected.Contains(_items[i])) ctx.DrawRectangle(selected, null, rect, 6, 6);
            else if (i == _hover) ctx.DrawRectangle(hover, null, rect, 6, 6);
            IconDraw.Draw(ctx, _items[i], rect.Deflate(Pad), color, _style);
        }
    }

    ISolidColorBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b : Brushes.Gray;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        int i = IndexAt(e.GetPosition(this));
        if (i == _hover) return;
        _hover = i;
        ToolTip.SetIsOpen(this, false);
        ToolTip.SetTip(this, i < 0 ? null : _items[i].Name);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        _hover = -1;
        ToolTip.SetTip(this, null);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        int i = IndexAt(e.GetPosition(this));
        if (i < 0) return;
        var mods = e.KeyModifiers;
        if (mods.HasFlag(KeyModifiers.Shift) && _anchor >= 0)
        {
            if (!mods.HasFlag(KeyModifiers.Control)) _selected.Clear();
            for (int k = Math.Min(_anchor, i); k <= Math.Max(_anchor, i); k++) _selected.Add(_items[k]);
        }
        else if (mods.HasFlag(KeyModifiers.Control))
        {
            if (!_selected.Remove(_items[i])) _selected.Add(_items[i]);
            _anchor = i;
        }
        else
        {
            _selected.Clear();
            _selected.Add(_items[i]);
            _anchor = i;
        }
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control) _selected.UnionWith(_items);
        else if (e.Key == Key.Escape) _selected.Clear();
        else return;
        e.Handled = true;
        InvalidateVisual();
        SelectionChanged?.Invoke();
    }
}

/// <summary>A built-in UI icon (Assets/ui/&lt;Icon&gt;.svg) in the foreground color, 18px.</summary>
public sealed class UiIcon : Control
{
    public static readonly StyledProperty<string> IconProperty = AvaloniaProperty.Register<UiIcon, string>(nameof(Icon), "");
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextBlock.ForegroundProperty.AddOwner<UiIcon>();
    static readonly Dictionary<string, IconItem> Cache = [];

    public string Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    static UiIcon() => AffectsRender<UiIcon>(IconProperty, ForegroundProperty);

    protected override Size MeasureOverride(Size availableSize) => new(18, 18);

    public override void Render(DrawingContext ctx)
    {
        if (Icon == "") return;
        if (!Cache.TryGetValue(Icon, out var item)) Cache[Icon] = item = IconDraw.UiIcon(Icon);
        var color = (Foreground as ISolidColorBrush)?.Color ?? Colors.Gray;
        IconDraw.Draw(ctx, item, new Rect(0, 0, 18, 18), color, new Style(null, 2, 18, false));
    }
}
