using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Reports;
using ECDMS.Application.Screens;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «خريطة الحوادث» — نقاط الحوادث والبلاغات الفعلية خلف <see cref="IIncidentService"/>
/// و<see cref="IReportService"/> خلف صلاحيتَي العرض، مع تصفية بالخطورة وإظهار/إخفاء
/// لكل طبقة (docs/phase-0/02 ج10). القياس بصلاحية <c>map.measure</c> فقط: نقرتان
/// ترسمان مسافة هافرساً بالكيلومترات على الإحداثيات الحقيقية. مصدر الطبقة الأساسية
/// (MBTiles محلية أو OSM أونلاين) يقرّره وجود الملف ويُعرض في الشريط السفلي — لا طبقة
/// وهمية: غياب البيانات يعني تنبيهاً صريحاً لا فراغاً صامتاً.
/// </summary>
public sealed partial class MapViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1371, "MapActionFailed"),
            "Map screen action failed: {Action}");

    private readonly IIncidentService _incidents;
    private readonly IReportService _reports;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly ILogger<MapViewModel> _logger;

    private IReadOnlyList<IncidentView> _allIncidents = [];
    private IReadOnlyList<ReportView> _allReports = [];

    private readonly List<(double Lon, double Lat)> _measurePoints = [];

    public MapViewModel(
        IIncidentService incidents,
        IReportService reports,
        ISessionService session,
        INavigationService navigation,
        ILogger<MapViewModel> logger)
    {
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Subscribe to incident changes for real-time sync
        _incidents.IncidentChanged += (s, e) => { _ = LoadAsync(); };

        SelectedSeverityFilter = SeverityFilterOptions[0];
    }

    public override string Route => ScreenRoutes.Map;

    public override string Title => "خريطة الحوادث";

    public ObservableCollection<MapPoint> IncidentPoints { get; } = [];

    public ObservableCollection<MapPoint> ReportPoints { get; } = [];

    public IReadOnlyList<SeverityFilterOption> SeverityFilterOptions { get; } =
    [
        new("كل الخطورات", null),
        new("طارئ", SeverityLevel.Critical),
        new("عاجل", SeverityLevel.High),
        new("متوسط", SeverityLevel.Medium),
        new("منخفض", SeverityLevel.Low),
    ];

    [ObservableProperty]
    private SeverityFilterOption? selectedSeverityFilter;

    [ObservableProperty]
    private bool showIncidents = true;

    [ObservableProperty]
    private bool showReports = true;

    [ObservableProperty]
    private MapPoint? selectedPoint;

    /// <summary>منع طبقة البلاغات (report.view_all) — منفصل عن الحوادث.</summary>
    [ObservableProperty]
    private string reportsBlockedMessage = string.Empty;

    [ObservableProperty]
    private bool canMeasure;

    [ObservableProperty]
    private bool isMeasuring;

    [ObservableProperty]
    private string measureLabel = "القياس متوقف — فعّله ثم انقر نقطتين على الخريطة.";

    /// <summary>عدّاد يتغيّر بعد كل إعادة تعبئة — يستدعيه View لإعادة بناء الطبقات.</summary>
    [ObservableProperty]
    private int mapRevision;

    partial void OnSelectedSeverityFilterChanged(SeverityFilterOption? value) => ApplyPoints();

    partial void OnShowIncidentsChanged(bool value) => MapRevision++;

    partial void OnShowReportsChanged(bool value) => MapRevision++;

    [RelayCommand]
    private async Task LoadAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            _allIncidents = await _incidents.ListAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.list", ex);
            SetError("تعذّر تحميل طبقة الحوادث — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.");
        }

        try
        {
            _allReports = await _reports.ListAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            ReportsBlockedMessage = ex.Message;
            _allReports = [];
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "report.list", ex);
            ReportsBlockedMessage = "تعذّر تحميل طبقة البلاغات — راجع سجل الأخطاء.";
            _allReports = [];
        }
        finally
        {
            IsBusy = false;
        }

        CanMeasure = actor.HasPermission("map.measure");
        ApplyPoints();
    }

    /// <summary>يحدّد نقطة بالمعيّر — يستدعيه View بعد الإصابة بالنقر.</summary>
    public void SelectById(Guid? id)
    {
        SelectedPoint = id is null
            ? null
            : IncidentPoints.FirstOrDefault(p => p.Id == id) ?? ReportPoints.FirstOrDefault(p => p.Id == id);
    }

    /// <summary>نقطة قياس جديدة (بإحداثياتlon/lat حقيقية) — تُستدعى من طبقة الواجهة.</summary>
    public void AddMeasurePoint(double lon, double lat)
    {
        _measurePoints.Add((lon, lat));

        if (_measurePoints.Count == 1)
        {
            MeasureLabel = "نقطة واحدة — انقر نقطة ثانية لعرض المسافة.";
            return;
        }

        var meters = 0.0;
        for (var i = 1; i < _measurePoints.Count; i++)
        {
            meters += HaversineMeters(
                _measurePoints[i - 1].Lon, _measurePoints[i - 1].Lat,
                _measurePoints[i].Lon, _measurePoints[i].Lat);
        }

        MeasureLabel = meters < 1000
            ? $"مسار {_measurePoints.Count} نقاط — {meters:F0} متر"
            : $"مسار {_measurePoints.Count} نقاط — {meters / 1000:F2} كم";
    }

    [RelayCommand]
    private void ToggleMeasure() => IsMeasuring = !IsMeasuring;

    [RelayCommand]
    private void ClearMeasure()
    {
        _measurePoints.Clear();
        IsMeasuring = false;
        MeasureLabel = "القياس متوقف — فعّله ثم انقر نقطتين على الخريطة.";
    }

    [RelayCommand]
    private void OpenSelected()
    {
        if (SelectedPoint is { IsIncident: true } point)
        {
            _navigation.Navigate(ScreenRoutes.IncidentDetail, point.Id);
        }
    }

    private void ApplyPoints()
    {
        var severity = SelectedSeverityFilter?.Severity;

        IncidentPoints.Clear();
        foreach (var incident in _allIncidents.Where(i => i.Lat is not null && i.Lon is not null)
                     .Where(i => severity is null || i.Severity == severity)
                     .OrderByDescending(i => i.Severity))
        {
            IncidentPoints.Add(new MapPoint(
                incident.Id,
                incident.ReferenceNo,
                incident.Title,
                incident.Lon!.Value,
                incident.Lat!.Value,
                IsIncident: true,
                incident.Severity,
                IncidentStatusLabels.Of(incident.Status),
                incident.TypeName,
                incident.Address));
        }

        ReportPoints.Clear();
        foreach (var report in _allReports.Where(r => r.Lat is not null && r.Lon is not null))
        {
            ReportPoints.Add(new MapPoint(
                report.Id,
                report.ReferenceNo,
                report.Description,
                report.Lon!.Value,
                report.Lat!.Value,
                IsIncident: false,
                null,
                string.Empty,
                report.TypeName,
                report.ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")));
        }

        SelectById(null);
        MapRevision++;
    }

    private static double HaversineMeters(double lon1, double lat1, double lon2, double lat2)
    {
        const double earthRadius = 6371000.0;
        static double ToRadians(double degrees) => degrees * Math.PI / 180.0;

        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2))
                * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * earthRadius * Math.Asin(Math.Sqrt(a));
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            BlockedMessage = _session.IsDemoMode
                ? "وضع العرض: الخريطة متاحة لحساب مصادَق عليه بصلاحية map.view فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الخريطة.";
            return null;
        }

        if (!actor.HasPermission("map.view"))
        {
            BlockedMessage = "لا تملك صلاحية عرض الخريطة (map.view) — راجع مسؤول النظام.";
            return null;
        }

        return actor;
    }
}

/// <summary>نقطة على الخريطة — حادث بخطورته وحالته أو بلاغ بوقت استلامه.</summary>
public sealed record MapPoint(
    Guid Id,
    string ReferenceNo,
    string Title,
    decimal Lon,
    decimal Lat,
    bool IsIncident,
    SeverityLevel? Severity,
    string StatusAr,
    string? TypeName,
    string? Meta)
{
    public string KindAr => IsIncident ? "حادث" : "بلاغ";

    public string SeverityAr => Severity switch
    {
        SeverityLevel.Critical => "طارئ",
        SeverityLevel.High => "عاجل",
        SeverityLevel.Medium => "متوسط",
        SeverityLevel.Low => "منخفض",
        null => string.Empty,
        _ => string.Empty,
    };

    public string TitleLabel => Title.Length > 90 ? Title[..90] + "…" : Title;

    public string TypeNameLabel => string.IsNullOrWhiteSpace(TypeName) ? "بلا نوع مسجّل" : TypeName;

    public string MetaLabel => string.IsNullOrWhiteSpace(Meta) ? "بلا موقع موصوف" : Meta;
}

/// <summary>خيار تصفية الخطورة — القيمة الفارغة تعني كل الخطورات.</summary>
public sealed record SeverityFilterOption(string Label, SeverityLevel? Severity);
