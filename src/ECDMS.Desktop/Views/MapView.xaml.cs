using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using BruTile.MbTiles;
using BruTile.Predefined;
using ECDMS.Desktop.ViewModels;
using ECDMS.Domain.Enums;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Nts;
using Mapsui.Projections;
using Mapsui.Styles;
using Mapsui.Tiling.Layers;
using NetTopologySuite.Geometries;
using SQLite;

namespace ECDMS.Desktop.Views;

/// <summary>
/// خريطة الحوادث — طبقة Mapsui هنا (عرض فقط): طبقة أساس محلية MBTiles إن وُجد الملف
/// وإلا OSM أونلاين موسوم، وطبقتا نقاط الحوادث والبلاغات تُبنى من بيانات الـViewModel،
/// والنقر يختار نقطة أو يضيف نقطة قياس. لا منطق أعمال — الحسابات في الـViewModel.
/// </summary>
public partial class MapView : UserControl, IDisposable
{
    private const string TileUserAgent = "ECDMS-Desktop/1.0 (Tripoli Municipality operations map)";

    private MemoryLayer _incidentsLayer = null!;
    private MemoryLayer _reportsLayer = null!;
    private MemoryLayer _measureLayer = null!;
    private Map _map = null!;
    private readonly List<MPoint> _measureWorld = [];

    private bool _subscribed;
    private bool _disposed;

    public MapView()
    {
        InitializeComponent();
        BuildMap();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void BuildMap()
    {
        var map = new Map();
        _map = map;
        _disposed = false;

        var mbtilesPath = Path.Combine(AppContext.BaseDirectory, "map", "tripoli.mbtiles");
        if (File.Exists(mbtilesPath))
        {
            var source = new MbTilesTileSource(new SQLiteConnectionString(mbtilesPath, true));
            map.Layers.Add(new TileLayer(source) { Name = "OSM محلي (MBTiles)" });
            AttributionText.Text = "© OpenStreetMap contributors • المصدر: بلاطات محلية MBTiles (تعمل بلا إنترنت)";
        }
        else
        {
            // احتياط أونلاين موسوم — يظهر بوضوح أنه ليس محلياً (شرط 02 ج10: المصدر ظاهر).
            var source = KnownTileSources.Create(
                KnownTileSource.OpenStreetMap,
                apiKey: null,
                persistentCache: null,
                configureHttpRequestMessage: request => request.Headers.UserAgent.ParseAdd(TileUserAgent),
                minZoomLevel: 0,
                maxZoomLevel: 19);
            map.Layers.Add(new TileLayer(source) { Name = "OSM (عبر الإنترنت)" });
            AttributionText.Text =
                "© OpenStreetMap contributors • المصدر: OSM عبر الإنترنت (لا يوجد ملف محلي — ابنِه بأداة tools/map)";
        }

        _incidentsLayer = new MemoryLayer("الحوادث") { Style = null, Features = [] };
        _reportsLayer = new MemoryLayer("البلاغات") { Style = null, Features = [] };
        _measureLayer = new MemoryLayer("القياس") { Style = null, Features = [] };
        map.Layers.Add(_incidentsLayer);
        map.Layers.Add(_reportsLayer);
        map.Layers.Add(_measureLayer);

        MapControl.Map = map;
        MapControl.MapTapped += OnMapTapped;

        // تركيز أولي على منطقة طرابلس (حدّ أقصى أدنى من السكربت tools/map/build_mbtiles.py).
        var (westX, southY) = SphericalMercator.FromLonLat(13.02, 32.78);
        var (eastX, northY) = SphericalMercator.FromLonLat(13.36, 32.99);
        MapControl.Map.Navigator.ZoomToBox(new MRect(westX, southY, eastX, northY));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_disposed)
        {
            // أُعيد إدراج العرض بعد التخلص — نبني خريطة جديدة بدل استخدام موارد مُطلقة.
            BuildMap();
        }

        if (DataContext is not MapViewModel viewModel)
        {
            return;
        }

        if (!_subscribed)
        {
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _subscribed = true;
        }

        RebuildFeatures();
        if (viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapViewModel.MapRevision))
        {
            RebuildFeatures();
        }
    }

    /// <summary>يبني ميزات الطبقتين من بيانات الـViewModel المفلترة (على خيط الواجهة دائماً).</summary>
    private void RebuildFeatures()
    {
        if (DataContext is not MapViewModel viewModel || MapControl.Map is null)
        {
            return;
        }

        var incidents = new List<IFeature>();
        if (viewModel.ShowIncidents)
        {
            foreach (var point in viewModel.IncidentPoints)
            {
                incidents.Add(CreatePointFeature(point, SeverityColor(point.Severity), SymbolType.Ellipse, 0.75f));
            }
        }

        var reports = new List<IFeature>();
        if (viewModel.ShowReports)
        {
            foreach (var point in viewModel.ReportPoints)
            {
                reports.Add(CreatePointFeature(point, new Color(107, 114, 128), SymbolType.Rectangle, 0.5f));
            }
        }

        _incidentsLayer.Features = incidents;
        _incidentsLayer.FeaturesWereModified();
        _reportsLayer.Features = reports;
        _reportsLayer.FeaturesWereModified();
        MapControl.Map.RefreshGraphics();
    }

    private static PointFeature CreatePointFeature(MapPoint point, Color color, SymbolType symbolType, float scale)
    {
        var (x, y) = SphericalMercator.FromLonLat((double)point.Lon, (double)point.Lat);
        var feature = new PointFeature(new MPoint(x, y));
        feature["id"] = point.Id;
        feature["ref"] = point.ReferenceNo;
        feature.Styles.Add(new SymbolStyle
        {
            SymbolType = symbolType,
            Fill = new Brush(color),
            Outline = new Pen(new Color(255, 255, 255), 1.5),
            SymbolScale = scale,
            UnitType = UnitType.Pixel,
        });
        return feature;
    }

    private void OnMapTapped(object? sender, MapEventArgs e)
    {
        if (DataContext is not MapViewModel viewModel)
        {
            return;
        }

        if (viewModel.IsMeasuring && viewModel.CanMeasure)
        {
            var (lon, lat) = SphericalMercator.ToLonLat(e.WorldPosition.X, e.WorldPosition.Y);
            viewModel.AddMeasurePoint(lon, lat);
            _measureWorld.Add(e.WorldPosition);
            RedrawMeasure();
            return;
        }

        var info = e.GetMapInfo(new ILayer[] { _incidentsLayer, _reportsLayer });
        if (info.Feature?["id"] is Guid id)
        {
            viewModel.SelectById(id);
        }
        else
        {
            viewModel.SelectById(null);
        }
    }

    /// <summary>خط المسار + علامات النقاط — يُعاد بناؤها بعد كل نقرة قياس.</summary>
    private void RedrawMeasure()
    {
        var features = new List<IFeature>();

        if (_measureWorld.Count >= 2)
        {
            var coordinates = _measureWorld.Select(p => new Coordinate(p.X, p.Y)).ToArray();
            var line = new GeometryFeature(new LineString(coordinates));
            line.Styles.Add(new VectorStyle
            {
                Line = new Pen(new Color(37, 99, 235), 3),
                Outline = new Pen(new Color(255, 255, 255), 1),
            });
            features.Add(line);
        }

        foreach (var point in _measureWorld)
        {
            var marker = new PointFeature(point);
            marker.Styles.Add(new SymbolStyle
            {
                SymbolType = SymbolType.Ellipse,
                Fill = new Brush(new Color(37, 99, 235)),
                Outline = new Pen(new Color(255, 255, 255), 1),
                SymbolScale = 0.35f,
                UnitType = UnitType.Pixel,
            });
            features.Add(marker);
        }

        _measureLayer.Features = features;
        _measureLayer.FeaturesWereModified();
        MapControl.Map?.RefreshGraphics();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => Dispose();

    /// <summary>
    /// تحرير الموارد عند خروج العرض من الشجرة (تنقّل المستخدم): فك الاشتراكات
    /// وإطلاق الخريطة التي نملكها — CA1001 وملكية Mapsui (المراجع لا تبقى إلا حتى GC).
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        MapControl.MapTapped -= OnMapTapped;
        if (_subscribed && DataContext is MapViewModel viewModel)
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _subscribed = false;
        _map.Dispose();
        _disposed = true;
        GC.SuppressFinalize(this);
    }

    private static Color SeverityColor(SeverityLevel? severity) => severity switch
    {
        SeverityLevel.Critical => new Color(185, 28, 28),
        SeverityLevel.High => new Color(234, 88, 12),
        SeverityLevel.Medium => new Color(37, 99, 235),
        SeverityLevel.Low => new Color(22, 163, 74),
        _ => new Color(107, 114, 128),
    };
}
