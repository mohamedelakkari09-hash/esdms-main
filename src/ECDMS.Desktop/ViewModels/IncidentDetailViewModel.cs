using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Geo;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Reports;
using ECDMS.Application.Screens;
using ECDMS.Desktop.Views.Dialogs;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Domain.Rules;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «تفاصيل الحادث» — تُفتح بمعريّف من سجل الحوادث: الحقول الحالية وسجل الانتقالات
/// الكامل (إضافة-فقط)، وانتقال حالة واحد خلف جدول القواعد (السبب إلزامي حيث تلزمه
/// والإغلاق ≥ 10 أحرف)، وتغيير الخطورة بسبب مدوَّن، وربط بلاغ بالرقم المرجعي.
/// الرفض يظهر كما هو برسالته العربية — الواجهة لا تتجاوز الخدمة أبداً.
/// </summary>
public sealed partial class IncidentDetailViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1321, "IncidentActionFailed"),
            "Incident action failed: {Action}");

    private readonly IIncidentService _incidents;
    private readonly IReportService _reports;
    private readonly IGeocodingService _geocoding;
    private readonly ITaskService _tasks;
    private readonly IServiceDisruptionService _disruptions;
    private readonly ISessionService _session;
    private readonly ILogger<IncidentDetailViewModel> _logger;

    private Guid? _incidentId;

    public IncidentDetailViewModel(
        IIncidentService incidents,
        IReportService reports,
        IGeocodingService geocoding,
        ITaskService tasks,
        IServiceDisruptionService disruptions,
        ISessionService session,
        ILogger<IncidentDetailViewModel> logger)
    {
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _geocoding = geocoding ?? throw new ArgumentNullException(nameof(geocoding));
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _disruptions = disruptions ?? throw new ArgumentNullException(nameof(disruptions));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.IncidentDetail;

    public override string Title => "تفاصيل الحادث";

    /// <summary>خيارات الخطورة لتغيير الخطورة (R-05).</summary>
    public IReadOnlyList<SeverityOption> SeverityOptions { get; } =
    [
        new(SeverityLevel.Critical, "طارئ"),
        new(SeverityLevel.High, "عاجل"),
        new(SeverityLevel.Medium, "متوسط"),
        new(SeverityLevel.Low, "منخفض"),
    ];

    /// <summary>خيارات الحالة المسموحة فقط بناءً على الحالة الحالية (R-01).</summary>
    public IReadOnlyList<StatusOption> AllowedStatusOptions =>
        Incident is null ? [] :
        IncidentStatusTransitions.AllowedTransitions(Incident.Status)
            .Select(s => new StatusOption(s, IncidentStatusLabels.Of(s)))
            .ToList();

    public ObservableCollection<StatusChangeRow> History { get; } = [];

    [ObservableProperty]
    private IncidentView? incident;

    [ObservableProperty]
    private string statusAr = string.Empty;

    [ObservableProperty]
    private string severityAr = string.Empty;

    // انتقال الحالة.
    [ObservableProperty]
    private IncidentStatus? targetStatus;

    /// <summary>رسالة جاهزية الإغلاق — تظهر عند اختيار "مغلق" من القائمة، تلخص المهام والانقطاعات المفتوحة.</summary>
    [ObservableProperty]
    private string closeReadinessMessage = string.Empty;

    [ObservableProperty]
    private string transitionReason = string.Empty;

    [ObservableProperty]
    private string transitionNotes = string.Empty;

    // تغيير الخطورة.
    [ObservableProperty]
    private SeverityLevel? targetSeverity;

    [ObservableProperty]
    private string severityReason = string.Empty;

    // ربط بلاغ.
    [ObservableProperty]
    private string linkReportReference = string.Empty;

    // إحداثيات قابلة للتعديل.
    [ObservableProperty]
    private string editableLat = string.Empty;

    [ObservableProperty]
    private string editableLon = string.Empty;

    // Geocoding.
    [ObservableProperty]
    private string geoQuery = string.Empty;

    public ObservableCollection<GeoResult> GeoResults { get; } = [];

    [ObservableProperty]
    private GeoResult? selectedGeoResult;

    partial void OnSelectedGeoResultChanged(GeoResult? value)
    {
        if (value is not null)
        {
            SelectGeoResult(value);
        }
    }

    partial void OnTargetStatusChanged(IncidentStatus? value)
    {
        if (value == IncidentStatus.Closed && Incident is not null)
        {
            _ = LoadCloseReadinessAsync();
        }
        else
        {
            CloseReadinessMessage = string.Empty;
        }
    }

    [RelayCommand]
    private async Task SearchAddressAsync()
    {
        if (string.IsNullOrWhiteSpace(GeoQuery))
        {
            return;
        }

        GeoResults.Clear();
        IsBusy = true;
        try
        {
            var results = await _geocoding.SearchAsync(GeoQuery);
            foreach (var r in results)
            {
                GeoResults.Add(r);
            }

            if (GeoResults.Count == 0)
            {
                StatusMessage = "لم يتم العثور على نتائج — جرّب عنواناً مختلفاً.";
            }
            else
            {
                StatusMessage = $"تم العثور على {GeoResults.Count} نتيجة — اختر واحدة.";
            }
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "geocoding.search", ex);
            StatusMessage = "تعذّر البحث — تحقق من اتصال الإنترنت.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SelectGeoResult(GeoResult? result)
    {
        if (result is null)
        {
            return;
        }

        EditableLat = result.Lat.ToString("F6");
        EditableLon = result.Lon.ToString("F6");
        StatusMessage = $"تم تحديد: {result.DisplayName}";
    }

    /// <summary>تُستدعى من مصنع المسار بالمعريّد الممرَّر مع التنقّل.</summary>
    public void SetIncident(Guid? incidentId)
    {
        _incidentId = incidentId;
        MissingMessage = incidentId is null
            ? "لم يُحدد حادث — افتح واحداً من سجل الحوادث."
            : string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (_incidentId is not Guid incidentId)
        {
            MissingMessage = "لم يُحدد حادث — افتح واحداً من سجل الحوادث.";
            return;
        }

        ClearMessages();

        var actor = _session.Current;
        if (actor is null)
        {
            SetBlocked(_session.IsDemoMode
                ? "وضع العرض: تفاصيل الحادث متاحة لحساب مصادَق عليه بصلاحية incident.view فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الحوادث.");
            return;
        }

        IsBusy = true;
        try
        {
            var view = await _incidents.GetAsync(actor.Id, incidentId);

            Incident = view;
            StatusAr = IncidentStatusLabels.Of(view.Status);
            SeverityAr = IncidentSeverityLabels.Of(view.Severity);
            MissingMessage = string.Empty;
            SetBlocked(string.Empty);

            EditableLat = view.Lat?.ToString() ?? string.Empty;
            EditableLon = view.Lon?.ToString() ?? string.Empty;

            History.Clear();
            foreach (var change in view.StatusHistory)
            {
                History.Add(StatusChangeRow.From(change));
            }

            if (view.StatusHistory.Count == 0)
            {
                History.Add(StatusChangeRow.System("هذا الحادث لم يُسجَّل له أي انتقال بعد."));
            }

            // تحديث خيارات الحالة المسموحة بعد التحميل
            OnPropertyChanged(nameof(AllowedStatusOptions));
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            MissingMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.load", ex);
            SetError("تعذّر تحميل الحادث — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadCloseReadinessAsync()
    {
        if (Incident is null)
        {
            CloseReadinessMessage = string.Empty;
            return;
        }

        var actor = _session.Current;
        if (actor is null)
        {
            CloseReadinessMessage = string.Empty;
            return;
        }

        try
        {
            var tasks = await _tasks.ListForIncidentAsync(actor.Id, Incident.Id);
            var disruptions = await _disruptions.ListForIncidentAsync(actor.Id, Incident.Id);

            var openTasks = tasks
                .Where(t => t.Status != Domain.Enums.TaskStatus.Completed && t.Status != Domain.Enums.TaskStatus.Cancelled)
                .Select(t => t.ReferenceNo)
                .ToList();

            var activeDisruptions = disruptions
                .Where(d => d.Status == Domain.Enums.ServiceDisruptionStatus.Active)
                .Select(d => d.ServiceName)
                .ToList();

            var parts = new List<string>();

            if (openTasks.Count > 0)
            {
                parts.Add($"هناك {openTasks.Count} مهمة{(openTasks.Count == 1 ? "" : "م")} مفتوحة: {string.Join("، ", openTasks)}");
            }

            if (activeDisruptions.Count > 0)
            {
                parts.Add($"هناك {activeDisruptions.Count} خدمة{(activeDisruptions.Count == 1 ? "" : "م")} متعطلة: {string.Join("، ", activeDisruptions)}");
            }

            CloseReadinessMessage = parts.Count > 0
                ? "⚠️ لا يمكن الإغلاق حالياً:\n" + string.Join("\n", parts) + "\n\nأكمل المهام واستعد الخدمات أولاً، أو استخدم إغلاقاً استثنائياً (يتطلب صلاحية incident.close_override)."
                : "✅ جاهز للإغلاق: لا توجد مهام مفتوحة ولا خدمات متعطلة.";
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.close_readiness", ex);
            CloseReadinessMessage = "تعذّر فحص جاهزية الإغلاق — راجع سجل الأخطاء.";
        }
    }

    [RelayCommand]
    private async Task TransitionAsync()
    {
        if (Incident is null || TargetStatus is not { } target)
        {
            ErrorMessage = "اختر الحالة البديلة أولاً — الانتقال يُنفَّذ واحداً واحداً خلف جدول القواعد.";
            return;
        }

        // تأكيد الإغلاق — إجراء لا يُردّ
        if (target == IncidentStatus.Closed
            && !ConfirmDialog.Ask("تأكيد إغلاق الحادث",
                "هل أنت متأكد من إغلاق هذا الحادث؟",
                detail: "لا يمكن إعادة فتح الحادث بعد الإغلاق إلا عبر عملية منفصلة."))
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            var updated = await _incidents.TransitionAsync(
                actor.Id, Incident.Id, target, TransitionReason, TransitionNotes);

            StatusMessage = $"انتقل الحادث إلى «{IncidentStatusLabels.Of(target)}» وسُجَّل في السجل الزمني.";
            TransitionReason = string.Empty;
            TransitionNotes = string.Empty;
            TargetStatus = null;
            await ApplyAsync(updated, actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            // رفض الانتقال (R-01/R-02/R-03) يُعرض كما هو — يشرح المسموح والسبب المطلوب.
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.transition", ex);
            SetError("تعذّر تنفيذ الانتقال — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ChangeSeverityAsync()
    {
        if (Incident is null || TargetSeverity is not { } severity)
        {
            ErrorMessage = "اختر الخطورة الجديدة أولاً.";
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            var updated = await _incidents.ChangeSeverityAsync(
                actor.Id, Incident.Id, severity, SeverityReason);

            StatusMessage = $"تغيّرت الخطورة إلى «{IncidentSeverityLabels.Of(severity)}» بسبب مدوَّن في التدقيق.";
            SeverityReason = string.Empty;
            TargetSeverity = null;
            await ApplyAsync(updated, actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.change_severity", ex);
            SetError("تعذّر تغيير الخطورة — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UpdateCoordinatesAsync()
    {
        if (Incident is null)
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        if (!decimal.TryParse(EditableLat, out var lat) || !decimal.TryParse(EditableLon, out var lon))
        {
            SetError("إحداثيات غير صالحة — أدخل أرقاماً (خط العرض، خط الطول).");
            return;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            var updated = await _incidents.UpdateCoordinatesAsync(actor.Id, Incident.Id, lat, lon);
            StatusMessage = "تم تحديث إحداثيات الحادث.";
            await ApplyAsync(updated, actor.Id);
            EditableLat = updated.Lat?.ToString() ?? string.Empty;
            EditableLon = updated.Lon?.ToString() ?? string.Empty;
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.update_coordinates", ex);
            SetError("تعذّر تحديث الإحداثيات — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SelectOnMap()
    {
        var dialog = new Views.Dialogs.MapPickerDialog();
        if (dialog.ShowDialog() == true && dialog.SelectedLat.HasValue && dialog.SelectedLon.HasValue)
        {
            EditableLat = dialog.SelectedLat.Value.ToString("F6");
            EditableLon = dialog.SelectedLon.Value.ToString("F6");
            StatusMessage = $"تم تحديد الموقع: خط العرض {dialog.SelectedLat:F6}، خط الطول {dialog.SelectedLon:F6}. " +
                            "اضغط 'حفظ الإحداثيات' لتطبيق التغيير.";
        }
    }

    [RelayCommand]
    private void GetDirections()
    {
        if (Incident is null || Incident.Lat is null || Incident.Lon is null)
        {
            StatusMessage = "لا توجد إحداثيات لهذا الحادث — أضفها أولاً.";
            return;
        }

        var url = $"https://www.google.com/maps?q={Incident.Lat},{Incident.Lon}";
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "directions.open", ex);
            StatusMessage = "تعذّر فتح تطبيق الخرائط — تحقق من اتصال الإنترنت.";
        }
    }

    [RelayCommand]
    private async Task LinkReportAsync()
    {
        if (Incident is null)
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            var linked = await _reports.LinkToIncidentByReferenceAsync(
                actor.Id, LinkReportReference, Incident.Id);

            StatusMessage = $"رُبط البلاغ «{linked.ReferenceNo}» بالحادث — ومنع الرابط المكرر مفعّل.";
            LinkReportReference = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "report.link", ex);
            SetError("تعذّر ربط البلاغ — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>يعيد استخدام ناتج إجراء ثم يعيد تحميل السجل والتاريخ من القاعدة.</summary>
    private async Task ApplyAsync(IncidentView updated, Guid actorId)
    {
        Incident = updated;
        StatusAr = IncidentStatusLabels.Of(updated.Status);
        SeverityAr = IncidentSeverityLabels.Of(updated.Severity);

        var fresh = await _incidents.GetAsync(actorId, updated.Id);
        Incident = fresh;

        History.Clear();
        foreach (var change in fresh.StatusHistory)
        {
            History.Add(StatusChangeRow.From(change));
        }

        // تحديث خيارات الحالة المسموحة بعد أي تغيير
        OnPropertyChanged(nameof(AllowedStatusOptions));
    }

    private AuthenticatedUser? RequireActor()
    {
        if (_session.Current is { } actor)
        {
            return actor;
        }

        SetBlocked(_session.IsDemoMode
            ? "وضع العرض: إجراءات الحادث متاحة لحساب مصادَق عليه بصلاحيات incident.* فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحيات الحوادث.");
        return null;
    }
}

/// <summary>خيار حالة دورة الحياة (قيمة + تسمية عربية).</summary>
public sealed record StatusOption(IncidentStatus Value, string Label);

/// <summary>سطر سجل الانتقالات للعرض — الحالات مترجمة والمنفّذ والسبب كما هي.</summary>
public sealed record StatusChangeRow(
    string FromAr,
    string ToAr,
    string ChangedBy,
    string ChangedAtLabel,
    string? Reason,
    string? Notes)
{
    public static StatusChangeRow From(StatusChangeView change) =>
        new(
            IncidentStatusLabels.Of(change.FromStatus),
            IncidentStatusLabels.Of(change.ToStatus),
            change.ChangedByUsername ?? "النظام",
            change.ChangedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
            change.Reason,
            change.Notes);

    public static StatusChangeRow System(string note) =>
        new("—", "—", "النظام", string.Empty, note, null);
}
