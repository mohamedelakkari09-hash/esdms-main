using System;
using System.IO;
using System.Windows;
using BruTile.MbTiles;
using BruTile.Predefined;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Projections;
using Mapsui.Tiling.Layers;
using SQLite;

namespace ECDMS.Desktop.Views.Dialogs;

/// <summary>نافذة اختيار موقع على الخريطة — تُعيد إحداثيات النقر.</summary>
public partial class MapPickerDialog : Window
{
    private const string TileUserAgent = "ECDMS-Desktop/1.0 (Tripoli Municipality operations map)";

    private Map _map = null!;
    private double? _selectedLon;
    private double? _selectedLat;

    public double? SelectedLon => _selectedLon;
    public double? SelectedLat => _selectedLat;

    public MapPickerDialog()
    {
        InitializeComponent();
        BuildMap();
    }

    private void BuildMap()
    {
        var map = new Map();
        _map = map;

        var mbtilesPath = Path.Combine(AppContext.BaseDirectory, "map", "tripoli.mbtiles");
        if (File.Exists(mbtilesPath))
        {
            var source = new MbTilesTileSource(new SQLiteConnectionString(mbtilesPath, true));
            map.Layers.Add(new TileLayer(source) { Name = "OSM محلي (MBTiles)" });
        }
        else
        {
            var source = KnownTileSources.Create(
                KnownTileSource.OpenStreetMap,
                apiKey: null,
                persistentCache: null,
                configureHttpRequestMessage: request => request.Headers.UserAgent.ParseAdd(TileUserAgent),
                minZoomLevel: 0,
                maxZoomLevel: 19);
            map.Layers.Add(new TileLayer(source) { Name = "OSM (عبر الإنترنت)" });
        }

        MapControl.Map = map;
        MapControl.MapTapped += OnMapTapped;

        // تركز على منطقة طرابلس
        var (westX, southY) = SphericalMercator.FromLonLat(13.02, 32.78);
        var (eastX, northY) = SphericalMercator.FromLonLat(13.36, 32.99);
        MapControl.Map.Navigator.ZoomToBox(new MRect(westX, southY, eastX, northY));
    }

    private void OnMapTapped(object? sender, MapEventArgs e)
    {
        var (lon, lat) = SphericalMercator.ToLonLat(e.WorldPosition.X, e.WorldPosition.Y);
        _selectedLon = lon;
        _selectedLat = lat;
        CoordinatesText.Text = $"{lat:F6}, {lon:F6}";
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
