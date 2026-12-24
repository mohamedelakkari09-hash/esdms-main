using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «شاشة الحوادث» — الأحداث عبر <see cref="IIncidentService"/> (incident.view):
/// عرض قائمة، تحديد، وفتح التفاصيل — لا يوجد منطق أعمال هنا salvo الربط بالخدمة.
/// </summary>
public sealed partial class IncidentsViewModel : BaseViewModel
{
    private static readonly Action<ILogger, Exception?> LoadFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1311, "IncidentsLoadFailed"),
            "Failed to load incidents list");

    private readonly IIncidentService _incidents;
    private readonly INavigationService _navigation;
    private readonly ISessionService _session;
    private readonly ILogger<IncidentsViewModel> _logger;

    public IncidentsViewModel(
        IIncidentService incidents,
        INavigationService navigation,
        ISessionService session,
        ILogger<IncidentsViewModel> logger)
    {
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // Subscribe to incident changes for real-time sync
        _incidents.IncidentChanged += OnIncidentChanged;
    }

    [RelayCommand]
    private void CreateIncident()
    {
        _navigation.Navigate(ScreenRoutes.CreateIncident);
    }

    public ObservableCollection<IncidentRow> Incidents { get; } = [];

    [ObservableProperty]
    private IncidentRow? selectedIncident;

    private void OnIncidentChanged(object? sender, IncidentChangedEventArgs e)
    {
        // Refresh the list on the UI thread
        _ = LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ClearMessages();

        var actor = _session.Current;
        if (actor is null)
        {
            SetBlocked(_session.IsDemoMode
                ? "إيقاف مؤقت: الحدث مسجل — لا يمكنك عرض قائمة الأحداث لأنك لا تملك صلاحية incident.view."
                : "لا يمكن عرض الأرقام — الحدث لا يتوفر لك (حاجة لصلاحيات عرض كافية).");
            return;
        }

        IsBusy = true;
        try
        {
            var incidents = await _incidents.ListAsync(actor.Id);

            Incidents.Clear();
            foreach (var incident in incidents)
            {
                Incidents.Add(IncidentRow.From(incident));
            }

            SetBlocked(string.Empty);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            LoadFailedLog(_logger, ex);
            SetError("فشل تحميل قائمة الأحداث — تحقق من سجل الأخطاء لرؤية التفاصيل أو التحقق من اتصالك بقاعدة البيانات.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenIncident()
    {
        if (SelectedIncident is null)
        {
            return;
        }

        if (_session.Current is null)
        {
            SetBlocked(_session.IsDemoMode
                ? "إيقاف مؤقت: الحدث محدد — لا يمكنك فتح تفاصيل الحدث لأنك لا تملك صلاحية incident.view."
                : "لا يمكن عرض الأرقام — لا يوجد حدث محدد.");
            return;
        }

        _navigation.Navigate(ScreenRoutes.IncidentDetail, SelectedIncident.Id);
    }

    public override string Route => ScreenRoutes.Incidents;

    public override string Title => "الحوادث";
}

/// <summary>صف حادث — رقم العرض والحالة والخطورة والتاريخ من قاعدة البيانات (المتطلب 04 ج).</summary>
public sealed record IncidentRow(
    Guid Id,
    string ReferenceNo,
    string Title,
    string TypeName,
    string StatusAr,
    string SeverityAr,
    string DiscoveredLabel)
{
    public static IncidentRow From(IncidentView incident) =>
        new(
            incident.Id,
            incident.ReferenceNo,
            incident.Title,
            incident.TypeName ?? "—",
            IncidentStatusLabels.Of(incident.Status),
            IncidentSeverityLabels.Of(incident.Severity),
            incident.DiscoveredAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
}

/// <summary>ترجم Label للحالة — العرض من الإenum (المتطلب 04 ج).</summary>
public static class IncidentStatusLabels
{
    public static string Of(IncidentStatus status) => status switch
    {
        IncidentStatus.New => "جديد",
        IncidentStatus.UnderReview => "قيد المراجعة",
        IncidentStatus.NeedMoreInfo => "بحاجة إلى معلومات إضافية",
        IncidentStatus.Verifying => "قيد التحقق",
        IncidentStatus.Confirmed => "مؤكد",
        IncidentStatus.Assessing => "قيد التقييم",
        IncidentStatus.AwaitingApproval => "في انتظار الاعتماد",
        IncidentStatus.Responding => "استجابة جارية",
        IncidentStatus.FieldMonitoring => "مراقبة ميدانية",
        IncidentStatus.UnderControl => "تحت السيطرة",
        IncidentStatus.Recovering => "جاري التعافي",
        IncidentStatus.AwaitingFinalReview => "في انتظار المراجعة النهائية",
        IncidentStatus.Closed => "مغلق",
        IncidentStatus.Reopened => "مُعاد فتحه",
        _ => status.ToString(),
    };
}

/// <summary>ترجم الخطورة — العرض من الإenum (حرج/عالي/متوسط/منخفض).</summary>
public static class IncidentSeverityLabels
{
    public static string Of(SeverityLevel severity) => severity switch
    {
        SeverityLevel.Critical => "حرج",
        SeverityLevel.High => "عالي",
        SeverityLevel.Medium => "متوسط",
        SeverityLevel.Low => "منخفض",
        _ => severity.ToString(),
    };
}
