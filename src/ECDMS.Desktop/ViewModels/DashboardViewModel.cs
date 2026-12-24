using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Dashboard;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «لوحة القيادة» — 12 مؤشراً محسوباً من قاعدة البيانات وقت الفتح (02 A11/T-24):
/// البلاطة غير المتاحة تظهر بسبب ظاهر (صلاحيات ناقصة) لا برقم مُفترض،
/// وآخر البلاغات والحوادث وزمن الاستجابة من الاستعلامات نفسها لا من نسخة كاش.
/// </summary>
public sealed partial class DashboardViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1370, "DashboardActionFailed"),
            "Dashboard action failed: {Action}");

    private readonly IDashboardService _dashboard;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly ILogger<DashboardViewModel> _logger;

    public DashboardViewModel(
        IDashboardService dashboard,
        ISessionService session,
        INavigationService navigation,
        ILogger<DashboardViewModel> logger)
    {
        _dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Dashboard;

    public override string Title => "لوحة القيادة";

    public ObservableCollection<IndicatorTile> Indicators { get; } = [];

    public ObservableCollection<DashboardReportRow> LatestReports { get; } = [];

    public ObservableCollection<DashboardIncidentRow> LatestIncidents { get; } = [];

    [ObservableProperty]
    private DashboardReportRow? selectedReport;

    [ObservableProperty]
    private DashboardIncidentRow? selectedIncident;

    [ObservableProperty]
    private string? averageResponseLabel;

    [ObservableProperty]
    private string generatedLabel = string.Empty;

    [ObservableProperty]
    private bool canViewReports;

    [ObservableProperty]
    private bool canViewIncidents;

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
            var snapshot = await _dashboard.GetSnapshotAsync(actor.Id);

            Indicators.Clear();
            foreach (var tile in snapshot.Indicators)
            {
                Indicators.Add(tile);
            }

            LatestReports.Clear();
            foreach (var report in snapshot.LatestReports)
            {
                LatestReports.Add(DashboardReportRow.From(report));
            }

            LatestIncidents.Clear();
            foreach (var incident in snapshot.LatestIncidents)
            {
                LatestIncidents.Add(DashboardIncidentRow.From(incident));
            }

            CanViewReports = snapshot.CanViewReports;
            CanViewIncidents = snapshot.CanViewIncidents;
            SelectedReport ??= LatestReports.FirstOrDefault();
            SelectedIncident ??= LatestIncidents.FirstOrDefault();

            AverageResponseLabel = snapshot.AverageResponseMinutes is { } minutes
                ? $"{Math.Round(minutes):0} دقيقة (لحوادث بدأ استجيب لها)"
                : "لا توجد حوادث باستجابة مسجَّلة بعد";
            GeneratedLabel = $"حُسبت المؤشرات: {snapshot.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            SetStatus("تم تحديث لوحة القيادة");
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "snapshot.load", ex);
            SetError("تعذّر حساب مؤشرات لوحة القيادة — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>فتح ملف الحادث المحدَّد من الجدول المصغّر.</summary>
    [RelayCommand]
    private void OpenIncident()
    {
        if (SelectedIncident is null)
        {
            SetError("اختر حادثاً من الجدول أولاً.");
            return;
        }

        ClearMessages();
        _navigation.Navigate(ScreenRoutes.IncidentDetail, SelectedIncident.Id);
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: لوحة القيادة متاحة لحساب مصادَق عليه — المؤشرات تُحسب من صلاحياتك الفعلية."
            : "لم يُسجَّل الدخول — سجّل الدخول لعرض مؤشرات لوحة القيادة.";
        return null;
    }
}

/// <summary>صف بلاغ في جدول اللوحة — الحالة مترجمة عربياً في الواجهة لا في السجل.</summary>
public sealed record DashboardReportRow(
    string ReferenceNo,
    DateTimeOffset ReceivedAt,
    string Channel,
    ReportVerificationStatus Status)
{
    public static DashboardReportRow From(LatestReportRow row) =>
        new(row.ReferenceNo, row.ReceivedAt, row.Channel, row.VerificationStatus);

    public string StatusAr => Status switch
    {
        ReportVerificationStatus.Received => "جديد",
        ReportVerificationStatus.UnderReview => "قيد المراجعة",
        ReportVerificationStatus.NeedMoreInfo => "بحاجة إلى استكمال",
        ReportVerificationStatus.Verified => "متحقق منه",
        ReportVerificationStatus.Rejected => "مرفوض",
        ReportVerificationStatus.Linked => "مرتبط بحادث",
        _ => Status.ToString(),
    };

    public string TimeLabel => ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}

/// <summary>صف حادث في جدول اللوحة — الحالة والخطورة بتسميتين عربيتين جاهزتين.</summary>
public sealed record DashboardIncidentRow(
    Guid Id,
    string ReferenceNo,
    string Title,
    IncidentStatus Status,
    SeverityLevel Severity,
    DateTimeOffset CreatedAt)
{
    public static DashboardIncidentRow From(LatestIncidentRow row) =>
        new(row.Id, row.ReferenceNo, row.Title, row.Status, row.Severity, row.CreatedAt);

    public string StatusAr => IncidentStatusLabels.Of(Status);

    public string SeverityAr => IncidentSeverityLabels.Of(Severity);

    public string TimeLabel => CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
}
