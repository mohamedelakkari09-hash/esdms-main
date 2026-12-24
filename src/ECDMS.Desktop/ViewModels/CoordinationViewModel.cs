using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Desktop.Views.Dialogs;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «الجهات والتنسيق» — دليل الجهات الخارجية وطلبات الدعم خلف <see cref="ICoordinationService"/>:
/// طلب برقم EXT-… (T-09: بلا جهة = رفض)، وتسجيل رد يملأ وقت الرد (T-10: رد على طلب
/// مغلق أو مُردَّد = رفض)، وإغلاق بسبب إلزامي. لا إرسال آلي إطلاقاً (D-09) —
/// كل مراسلة تسجيل يدوي كما تبلّغه الخدمة.
/// </summary>
public sealed partial class CoordinationViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1361, "CoordinationActionFailed"),
            "Coordination screen action failed: {Action}");

    private readonly ICoordinationService _coordination;
    private readonly IIncidentService _incidents;
    private readonly ISessionService _session;
    private readonly ILogger<CoordinationViewModel> _logger;

    private IReadOnlyList<CoordinationRequestView> _allRequests = [];

    public CoordinationViewModel(
        ICoordinationService coordination,
        IIncidentService incidents,
        ISessionService session,
        ILogger<CoordinationViewModel> logger)
    {
        _coordination = coordination ?? throw new ArgumentNullException(nameof(coordination));
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        SelectedStatusFilter = StatusFilterOptions[0];
    }

    public override string Route => ScreenRoutes.Coordination;

    public override string Title => "الجهات والتنسيق";

    public ObservableCollection<ExternalOrgOption> Organizations { get; } = [];

    public ObservableCollection<CoordinationRow> Requests { get; } = [];

    public ObservableCollection<IncidentOption> IncidentOptions { get; } = [];

    /// <summary>خيارات حالة الرد المسجَّل — Received/Declined فقط وفق 04 (هـ).</summary>
    public IReadOnlyList<ResponseOption> ResponseOptions { get; } =
    [
        new("قُبلت ( Received )", CoordinationStatus.Received),
        new("رُفضت ( Declined )", CoordinationStatus.Declined),
    ];

    public IReadOnlyList<CoordinationStatusFilter> StatusFilterOptions { get; } =
    [
        new("كل الحالات", null),
        new("مطلوبة", CoordinationStatus.Requested),
        new("مقبولة", CoordinationStatus.Received),
        new("مرفوضة", CoordinationStatus.Declined),
        new("جارية", CoordinationStatus.Ongoing),
        new("مغلقة", CoordinationStatus.Closed),
    ];

    [ObservableProperty]
    private ExternalOrgOption? selectedOrganization;

    [ObservableProperty]
    private CoordinationRow? selectedRequest;

    [ObservableProperty]
    private IncidentOption? selectedIncident;

    [ObservableProperty]
    private CoordinationStatusFilter? selectedStatusFilter;

    [ObservableProperty]
    private ResponseOption? selectedResponse;

    /// <summary>هل يملك المنفّذ تحرير الدليل (refdata.manage)؟ — للعرض فقط؛ الخدمة تفرض الصلاحية.</summary>
    [ObservableProperty]
    private bool canManageDirectory;

    // — تحرير دليل الجهات (إضافة/تعديل خلف refdata.manage) —
    [ObservableProperty]
    private string orgName = string.Empty;

    [ObservableProperty]
    private string orgContactInfo = string.Empty;

    /// <summary>الجهة المحددة للتعديل في الدليل — فارغة يعني وضع الإضافة.</summary>
    [ObservableProperty]
    private ExternalOrgOption? selectedDirectoryOrg;

    partial void OnSelectedDirectoryOrgChanged(ExternalOrgOption? value)
    {
        OrgName = value?.NameAr ?? string.Empty;
        OrgContactInfo = value?.ContactInfo ?? string.Empty;
    }

    // — نموذج طلب دعم —
    [ObservableProperty]
    private string supportType = string.Empty;

    [ObservableProperty]
    private string letterNo = string.Empty;

    // — حقول الرد والإغلاق —
    [ObservableProperty]
    private string responseNotes = string.Empty;

    [ObservableProperty]
    private string closeReason = string.Empty;

    partial void OnSelectedStatusFilterChanged(CoordinationStatusFilter? value) => ApplyFilter();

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
        CanManageDirectory = actor.HasPermission("refdata.manage");

        try
        {
            var organizations = await _coordination.ListOrganizationsAsync(actor.Id);

            Organizations.Clear();
            foreach (var organization in organizations)
            {
                Organizations.Add(organization);
            }

            SelectedOrganization ??= Organizations.FirstOrDefault();
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "organization.list", ex);
            ErrorMessage = "تعذّر تحميل دليل الجهات — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }

        try
        {
            var incidents = await _incidents.ListAsync(actor.Id);

            IncidentOptions.Clear();
            foreach (var incident in incidents)
            {
                IncidentOptions.Add(new IncidentOption(incident.Id, incident.ReferenceNo, incident.Title));
            }
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.list", ex);
        }
        finally
        {
            IsBusy = false;
        }

        await ReloadRequestsAsync();
    }

    [RelayCommand]
    private async Task SaveOrganizationAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(OrgName) || OrgName.Trim().Length < 2)
        {
            ErrorMessage = "اسم الجهة مطلوب بوصف واضح (حرفان فأكثر).";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var contact = string.IsNullOrWhiteSpace(OrgContactInfo) ? null : OrgContactInfo.Trim();

            if (SelectedDirectoryOrg is null)
            {
                var created = await _coordination.CreateOrganizationAsync(
                    actor.Id, OrgName.Trim(), contact);
                StatusMessage = $"أُضيفت الجهة «{created.NameAr}» إلى دليل التنسيق.";
            }
            else
            {
                var updated = await _coordination.UpdateOrganizationAsync(
                    actor.Id, SelectedDirectoryOrg.Id, OrgName.Trim(), contact);
                StatusMessage = $"عُدِّل صف الجهة «{updated.NameAr}» بقيد تدقيق.";
            }

            OrgName = string.Empty;
            OrgContactInfo = string.Empty;
            SelectedDirectoryOrg = null;

            await ReloadOrganizationsAsync();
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
            ActionFailedLog(_logger, "liaison.org_save", ex);
            ErrorMessage = "تعذّر حفظ صف الجهة — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CreateRequestAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        if (SelectedOrganization is null)
        {
            ErrorMessage = "اختر الجهة المستفيدة من دليل الجهات.";
            return;
        }

        if (string.IsNullOrWhiteSpace(SupportType))
        {
            ErrorMessage = "نوع الدعم المطلوب شرط.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var request = await _coordination.CreateRequestAsync(
                actor.Id,
                SelectedOrganization.Id,
                SelectedIncident.Id,
                SupportType.Trim(),
                string.IsNullOrWhiteSpace(LetterNo) ? null : LetterNo.Trim());

            StatusMessage = $"فُتح طلب {request.ReferenceNo} إلى «{request.OrgNameAr}» عن الحادث {SelectedIncident.ReferenceNo} — تسجيل يدوي بلا إرسال آلي (D-09).";
            SupportType = string.Empty;
            LetterNo = string.Empty;

            await ReloadRequestsAsync();
            SelectedRequest = Requests.FirstOrDefault(r => r.Id == request.Id);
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
            ActionFailedLog(_logger, "liaison.create_request", ex);
            ErrorMessage = "تعذّر فتح طلب التنسيق — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RecordResponseAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedRequest is null)
        {
            return;
        }

        if (SelectedResponse is null)
        {
            ErrorMessage = "اختر نتيجة الرد من القائمة (مقبولة أو مرفوضة).";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _coordination.RecordResponseAsync(
                actor.Id,
                SelectedRequest.Id,
                SelectedResponse.Status,
                string.IsNullOrWhiteSpace(ResponseNotes) ? null : ResponseNotes.Trim());

            StatusMessage = $"سُجِّل رد «{updated.OrgNameAr}» على الطلب {updated.ReferenceNo}: {(updated.Status == CoordinationStatus.Received ? "قُبلت" : "رُفضت")}.";
            ResponseNotes = string.Empty;

            await ReloadRequestsAsync();
            SelectedRequest = Requests.FirstOrDefault(r => r.Id == updated.Id);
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
            ActionFailedLog(_logger, "liaison.record_response", ex);
            ErrorMessage = "تعذّر تسجيل الرد — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CloseRequestAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedRequest is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(CloseReason) || CloseReason.Trim().Length < 5)
        {
            ErrorMessage = "سبب الإغلاق إلزامي (٥ أحرف فأكثر) ويبقى مع الطلب.";
            return;
        }

        if (!ConfirmDialog.Ask("تأكيد إغلاق طلب التنسيق",
            $"هل أنت متأكد من إغلاق الطلب «{SelectedRequest.ReferenceNo}»؟",
            detail: "يُسجَّل الإغلاق بسببه ووقته ويبقى في سجل التنسيق (R-06)."))
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var closed = await _coordination.CloseAsync(actor.Id, SelectedRequest.Id, CloseReason.Trim());

            StatusMessage = $"أُغلق الطلب {closed.ReferenceNo} بسبب مدوَّن.";
            CloseReason = string.Empty;

            await ReloadRequestsAsync();
            SelectedRequest = Requests.FirstOrDefault(r => r.Id == closed.Id);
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
            ActionFailedLog(_logger, "liaison.close", ex);
            ErrorMessage = "تعذّر إغلاق الطلب — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ReloadOrganizationsAsync()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            return;
        }

        try
        {
            var organizations = await _coordination.ListOrganizationsAsync(actor.Id);

            var selectedDirectoryId = SelectedDirectoryOrg?.Id;
            var selectedRequestId = SelectedOrganization?.Id;

            Organizations.Clear();
            foreach (var organization in organizations)
            {
                Organizations.Add(organization);
            }

            SelectedOrganization = Organizations.FirstOrDefault(o => o.Id == selectedRequestId)
                ?? Organizations.FirstOrDefault();
            SelectedDirectoryOrg = Organizations.FirstOrDefault(o => o.Id == selectedDirectoryId);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "organization.list", ex);
        }
    }

    private async Task ReloadRequestsAsync()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            _allRequests = await _coordination.ListAsync(actor.Id);
            BlockedMessage = string.Empty;
            ApplyFilter();
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "liaison.list", ex);
            ErrorMessage = "تعذّر تحميل طلبات التنسيق — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyFilter()
    {
        var selected = SelectedRequest?.Id;
        Requests.Clear();

        IEnumerable<CoordinationRequestView> query = _allRequests;
        if (SelectedStatusFilter?.Status is { } status)
        {
            query = query.Where(r => r.Status == status);
        }

        foreach (var request in query)
        {
            Requests.Add(CoordinationRow.From(request));
        }

        if (selected is not null)
        {
            SelectedRequest = Requests.FirstOrDefault(r => r.Id == selected);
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
            ? "وضع العرض: التنسيق مع الجهات متاح لحساب مصادَق عليه بصلاحيات liaison.* فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض دليل الجهات.";
        return null;
    }
}

/// <summary>صف طلب تنسيق للعرض — الجهة والحالة والمرجع والرد بترجمات عربية.</summary>
public sealed record CoordinationRow(
    Guid Id,
    string ReferenceNo,
    string OrgNameAr,
    Guid IncidentId,
    string IncidentReferenceNo,
    string SupportType,
    string? LetterNo,
    DateTimeOffset ReferredAt,
    DateTimeOffset? RespondedAt,
    CoordinationStatus Status,
    string? ResponseNotes)
{
    public static CoordinationRow From(CoordinationRequestView request) =>
        new(
            request.Id, request.ReferenceNo, request.OrgNameAr,
            request.IncidentId, request.IncidentReferenceNo, request.SupportType, request.LetterNo,
            request.ReferredAt, request.RespondedAt, request.Status, request.ResponseNotes);

    public string StatusAr => Status switch
    {
        CoordinationStatus.Requested => "مطلوبة",
        CoordinationStatus.Received => "مقبولة",
        CoordinationStatus.Declined => "مرفوضة",
        CoordinationStatus.Ongoing => "جارية",
        CoordinationStatus.Closed => "مغلقة",
        _ => Status.ToString(),
    };

    public string ReferredLabel => ReferredAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string RespondedLabel => RespondedAt is null ? "بلا رد مسجَّل" : RespondedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string LetterLabel => string.IsNullOrWhiteSpace(LetterNo) ? "بلا رقم مخاطبة" : LetterNo;

    public string NotesLabel => string.IsNullOrWhiteSpace(ResponseNotes) ? "بلا ملاحظات رد" : ResponseNotes;
}

/// <summary>خيار نتيجة رد جهة بترجمته العربية.</summary>
public sealed record ResponseOption(string Label, CoordinationStatus Status);

/// <summary>خيار تصفية بحالة الطلب — القيمة الفارغة تعني بلا تصفية.</summary>
public sealed record CoordinationStatusFilter(string Label, CoordinationStatus? Status);
