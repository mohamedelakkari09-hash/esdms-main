using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using BruTile.Predefined;
using Mapsui;
using Mapsui.Layers;
using Mapsui.Tiling.Layers;
using Mapsui.UI.Wpf;

namespace ECDMS.Desktop.Views;

/// <summary>شاشة لوحة القيادة — طلب حساب المؤشرات عند الظهور، لا منطق أعمال هنا.</summary>
public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.DashboardViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }

        // تهيئة الخريطة التفاعلية المدمجة في لوحة القيادة
        if (DashboardMap != null && DashboardMap.Map == null)
        {
            DashboardMap.Map = new Map();

            // طبقة أساس عبر الإنترنت (OSM) باستخدام KnownTileSources مثل MapView.MapPickerDialog
            var source = KnownTileSources.Create(
                KnownTileSource.OpenStreetMap,
                apiKey: null,
                persistentCache: null,
                minZoomLevel: 0,
                maxZoomLevel: 19);
            DashboardMap.Map.Layers.Add(new TileLayer(source) { Name = "OSM (عبر الإنترنت)" });
        }
    }
}

/// <summary>معكوس <see cref="BooleanToVisibilityConverter"/>: المتاح يعرض الجدول والمحجوب يعرض سبب المنع.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility.Collapsed;
}
