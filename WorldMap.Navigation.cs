using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace CS2RegionPicker;

public partial class WorldMap
{
    // Natural Earth 1:50m Admin 0, exterior rings in geographic coordinates.
    static readonly Lazy<StreamGeometry> Countries = new(() =>
    {
        using var gzip = new GZipStream(Application.GetResourceStream(new Uri("Countries.gz", UriKind.Relative)).Stream,
            CompressionMode.Decompress);
        var geometry = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var ctx = geometry.Open())
        {
            foreach (var ring in JsonSerializer.Deserialize<double[][][]>(gzip)!)
            {
                ctx.BeginFigure(new Point(ring[0][0], ring[0][1]), true, true);
                ctx.PolyLineTo(ring.Skip(1).Select(a => new Point(a[0], a[1])).ToArray(), true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    });

    readonly TextBlock _metrics = new() { FontSize = 13, Margin = new Thickness(0,4,0,0) };
    readonly Polyline _spark = new() { Height = 24, Stretch = Stretch.Fill, StrokeThickness = 2 };
    readonly DispatcherTimer _motion = new() { Interval = TimeSpan.FromMilliseconds(16) };
    double _target = 1;
    public event Action<MainWindow.PopItem>? FavoriteClicked;
    public event Action<Point>? LocationChosen;
    public bool Picking { get; set; }

    static string Country(string code)
    {
        try { return new System.Globalization.RegionInfo(code).DisplayName; }
        catch (ArgumentException) { return code; }
    }

    public void Configure(bool reset)
    {
        var s = App.Settings;
        _home = s.Latitude is double lat && s.Longitude is double lon ? (lat, lon) : null;
        if (reset) Center(s.Zoom, new Point(ActualWidth / 2, ActualHeight / 2));
        ScheduleOverlayRebuild();
    }

    void Center(double zoom, Point p)
    {
        _motion.Stop();
        _zoom = _target = zoom;
        _panX = ActualWidth / 2 - p.X * zoom;
        _panY = ActualHeight / 2 - p.Y * zoom;
        ClampPan();
        ApplyTransform();
        UpdateZoomDependent();
        ScheduleOverlayRebuild();
    }

    public void Zoom(double factor, Point? at = null)
    {
        var p = at ?? new Point((ActualWidth / 2 - _panX) / _zoom, (ActualHeight / 2 - _panY) / _zoom);
        if (factor == 0) { Center(1, p); return; }
        _target = Math.Clamp(_target * factor, 1, 8);
        _anchor = p;
        _motion.Tick -= ZoomStep;
        _motion.Tick += ZoomStep;
        _motion.Start();
    }

    Point _anchor;
    void ZoomStep(object? sender, EventArgs e)
    {
        double old = _zoom;
        bool end = !App.Settings.Animations || Math.Abs(_target - old) < .02;
        _zoom = end ? _target : old + (_target - old) * .32;
        _panX += _anchor.X * (old - _zoom);
        _panY += _anchor.Y * (old - _zoom);
        ClampPan();
        ApplyTransform();
        UpdateZoomDependent();
        if (end) { _motion.Stop(); ScheduleOverlayRebuild(); }
    }

    protected override void OnPreviewMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (!Picking || ActualWidth == 0 || ActualHeight == 0) return;
        Picking = false;
        e.Handled = true;
        var point = e.GetPosition(this);
        LocationChosen?.Invoke(new Point(point.X / ActualWidth * 360 - 180, 90 - point.Y / ActualHeight * 180));
    }

    DispatcherTimer? _click;
    MainWindow.PopItem? _waiting;
    void BindMarker(Ellipse hit, Canvas root, MainWindow.PopItem pop)
    {
        void FocusRegion()
        {
            if (pop.Coord is { } pos) Center(Math.Min(8, Math.Max(3, _zoom * 2)), Project(pos.Lat, pos.Lon));
        }
        hit.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_waiting == pop && e.ClickCount == 2)
            {
                _click?.Stop();
                _waiting = null;
                FocusRegion();
                return;
            }
            _click?.Stop();
            if (_waiting != null && IsEnabled) PopClicked?.Invoke(_waiting);
            _waiting = pop;
            _click = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime) };
            _click.Tick += (_, _) => FlushClick();
            _click.Start();
            PulseMarker(root);
        };
        hit.MouseRightButtonDown += (_, e) =>
        {
            e.Handled = true;
            var menu = new ContextMenu { Background = _infoBg, Foreground = _infoFg,
                FontFamily = System.Windows.Documents.TextElement.GetFontFamily(this) };
            void Add(string title, Action run)
            {
                var item = new MenuItem { Header = title };
                item.Click += (_, _) => run();
                menu.Items.Add(item);
            }
            Add(Loc.T(pop.IsAllowed ? "block_one" : "allow_one"), () => PopClicked?.Invoke(pop));
            Add((pop.Favorite ? "★  " : "☆  ") + Loc.T("favorites"), () => FavoriteClicked?.Invoke(pop));
            Add(Loc.T("zoom_to"), FocusRegion);
            menu.IsOpen = true;
        };
    }

    public void FlushClick()
    {
        _click?.Stop();
        _click = null;
        var pop = _waiting;
        _waiting = null;
        if (pop != null && IsEnabled) PopClicked?.Invoke(pop);
    }
}
