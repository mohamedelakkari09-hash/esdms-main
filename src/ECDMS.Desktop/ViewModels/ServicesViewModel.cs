using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «الخدمات البلدية» — اختيار حادث فعلي ثم انقطاعاته خلف <see cref="IServiceDisruptionService"/>:
/// تسجيل انقطاع خلف <c>service.manage</c> وقائمة الخدمة من خدمات البذر، والاستعادة
/// خلف <c>service.restore</c> تملأ وقت الاستعادة. فحص R-02 عند إغلاق الحادث يشترط
/// عدم بقاء انقطاع نشط — والشاشة تعرض الرفض كما تبلّغه الخدمة.
/// وقت الانقطاع في النموذج = لحظة الحفظ (تسجيل لحظي للانقطاع الميداني).
/// </summary>
public sealed partial class ServicesViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1354, "ServicesActionFailed"),
            "Municipal services screen action failed: {Action}");

    private readonly IServiceDisruptionService _disruptions;
    private readonly IIncidentService _incidents;
    private readonly ISessionService _session;
    private readonly ILogger<ServicesViewModel> _logger;

    public ServicesViewModel(
        IServiceDisruptionService disruptions,
        IIncidentService incidents,
        ISessionService session,
        ILogger<ServicesViewModel> logger)
    {
        _disruptions = disruptions ?? throw new ArgumentNullException(nameof(disruptions));
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Services;

    public override string Title => "الخدمات البلدية";

    public ObservableCollection<IncidentOption> IncidentOptions { get; } = [];

    public ObservableCollection<DisruptionRow> Disruptions { get; } = [];

    public ObservableCollection<MunicipalServiceOption> ServiceOptions { get; } = [];

    [ObservableProperty]
    private IncidentOption? selectedIncident;

    [ObservableProperty]
    private DisruptionRow? selectedDisruption;

    [ObservableProperty]
    private MunicipalServiceOption? selectedService;

    // — نموذج تسجيل انقطاع —
    [ObservableProperty]
    private string impactScope = string.Empty;

    [ObservableProperty]
    private string responsibleUnit = string.Empty;

    [ObservableProperty]
    private string plannedAction = string.Empty;

    /// <summary>ملاحظات الاستعادة للإجراء المختار.</summary>
    [ObservableProperty]
    private string restoreNotes = string.Empty;

    partial void OnSelectedIncidentChanged(IncidentOption? value) => _ = LoadDisruptionsAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var incidents = await _incidents.ListAsync(actor.Id);

            IncidentOptions.Clear();
            foreach (var incident in incidents)
            {
                IncidentOptions.Add(new IncidentOption(incident.Id, incident.ReferenceNo, incident.Title));
            }

            BlockedMessage = string.Empty;
            SelectedIncident ??= IncidentOptions.FirstOrDefault();
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.list", ex);
            ErrorMessage = "تعذّر تحميل الحوادث — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }

        try
        {
            var services = await _disruptions.ListServicesAsync(actor.Id);

            ServiceOptions.Clear();
            foreach (var service in services)
            {
                ServiceOptions.Add(service);
            }

            SelectedService ??= ServiceOptions.FirstOrDefault();
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "service.list", ex);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadDisruptionsAsync();
    }

    [RelayCommand]
    private async Task RecordDisruptionAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        if (SelectedService is null)
        {
            ErrorMessage = "اختر الخدمة المتأثرة من القائمة.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var disruption = await _disruptions.RecordAsync(
                actor.Id,
                SelectedService.Id,
                SelectedIncident.Id,
                string.IsNullOrWhiteSpace(ImpactScope) ? null : ImpactScope.Trim(),
                string.IsNullOrWhiteSpace(ResponsibleUnit) ? null : ResponsibleUnit.Trim(),
                string.IsNullOrWhiteSpace(PlannedAction) ? null : PlannedAction.Trim(),
                DateTimeOffset.UtcNow);

            StatusMessage = $"سُجِّل انقطاع خدمة «{disruption.ServiceName}» عن الحادث {SelectedIncident.ReferenceNo}.";
            ImpactScope = string.Empty;
            ResponsibleUnit = string.Empty;
            PlannedAction = string.Empty;

            await LoadDisruptionsAsync();
            SelectedDisruption = Disruptions.FirstOrDefault(d => d.Id == disruption.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "service.record", ex);
            ErrorMessage = "تعذّر تسجيل الانقطاع — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreDisruptionAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedDisruption is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var restored = await _disruptions.RestoreAsync(
                actor.Id,
                SelectedDisruption.Id,
                string.IsNullOrWhiteSpace(RestoreNotes) ? null : RestoreNotes.Trim());

            StatusMessage = $"استُعيدت خدمة «{restored.ServiceName}» — سُجِّل وقت الاستعادة في السجل.";
            RestoreNotes = string.Empty;

            await LoadDisruptionsAsync();
            SelectedDisruption = Disruptions.FirstOrDefault(d => d.Id == restored.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "service.restore", ex);
            ErrorMessage = "تعذّر الاستعادة — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadDisruptionsAsync()
    {
        var actor = _session.Current;
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var disruptions = await _disruptions.ListForIncidentAsync(actor.Id, SelectedIncident.Id);

            Disruptions.Clear();
            foreach (var disruption in disruptions)
            {
                Disruptions.Add(DisruptionRow.From(disruption));
            }

            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "service.list_for_incident", ex);
            ErrorMessage = "تعذّر تحميل انقطاعات الحادث — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: الخدمات المتأثرة متاحة لحساب مصادَق عليه بصلاحيات service.* فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الخدمات.";
        return null;
    }
}

/// <summary>صف انقطاع خدمة للعرض — الحالة والوقتان والنطاق المسؤول.</summary>
public sealed record DisruptionRow(
    Guid Id,
    string ServiceName,
    Guid IncidentId,
    string? ImpactScope,
    string? ResponsibleUnit,
    string? PlannedAction,
    DateTimeOffset OutageStart,
    DateTimeOffset? RestoredAt,
    ServiceDisruptionStatus Status,
    string? Notes)
{
    public static DisruptionRow From(ServiceDisruptionView disruption) =>
        new(
            disruption.Id, disruption.ServiceName, disruption.IncidentId,
            disruption.ImpactScope, disruption.ResponsibleUnit, disruption.PlannedAction,
            disruption.OutageStart, disruption.RestoredAt, disruption.Status, disruption.Notes);

    public string StatusAr => Status == ServiceDisruptionStatus.Active ? "نشطة" : "مستعادة";

    public string OutageLabel => OutageStart.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string RestoredLabel => RestoredAt is null ? "لم تُستعد بعد" : RestoredAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string ScopeLabel => string.IsNullOrWhiteSpace(ImpactScope) ? "بلا نطاق موصوف" : ImpactScope;

    public string UnitLabel => string.IsNullOrWhiteSpace(ResponsibleUnit) ? "بلا وحدة مسؤولة" : ResponsibleUnit;

    public string PlannedLabel => string.IsNullOrWhiteSpace(PlannedAction) ? "بلا إجراء مخطط" : PlannedAction;

    public string NotesLabel => string.IsNullOrWhiteSpace(Notes) ? "بلا ملاحظات" : Notes;
}
