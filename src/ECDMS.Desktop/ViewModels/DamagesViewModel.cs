using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Desktop.Views.Dialogs;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «الأضرار والمعاينات» — اختيار حادث فعلي ثم أضراره خلف <see cref="IDamageService"/>:
/// تسجيل برقم DMG-… (T-04: حادث واحد يحمل أضراراً بتقديرات مختلفة)، وتعديل ضرر
/// اُعتمدت تكلفته النهائية = رفض يظهر كما يبلّغ به الخدمة، واعتماد التكلفة يقفل
/// التعديل والأرشفة — ولا حذف جسدي (R-07): الأرشفة فقط.
/// </summary>
public sealed partial class DamagesViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1353, "DamagesActionFailed"),
            "Damages screen action failed: {Action}");

    private readonly IDamageService _damages;
    private readonly IIncidentService _incidents;
    private readonly ITeamService _teams;
    private readonly ISessionService _session;
    private readonly ILogger<DamagesViewModel> _logger;

    public DamagesViewModel(
        IDamageService damages,
        IIncidentService incidents,
        ITeamService teams,
        ISessionService session,
        ILogger<DamagesViewModel> logger)
    {
        _damages = damages ?? throw new ArgumentNullException(nameof(damages));
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _teams = teams ?? throw new ArgumentNullException(nameof(teams));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Damages;

    public override string Title => "الأضرار والمعاينات";

    public ObservableCollection<IncidentOption> IncidentOptions { get; } = [];

    public ObservableCollection<DamageRow> Damages { get; } = [];

    public ObservableCollection<DamageTeamOption> TeamOptions { get; } = [];

    public IReadOnlyList<SeverityOption> SeverityOptions { get; } =
    [
        new(SeverityLevel.Low, "منخفض"),
        new(SeverityLevel.Medium, "متوسط"),
        new(SeverityLevel.High, "عاجل"),
        new(SeverityLevel.Critical, "طارئ"),
    ];

    public IReadOnlyList<RemediationOption> RemediationOptions { get; } =
    [
        new("مفتوح", DamageRemediationStatus.Open),
        new("قيد المعالجة", DamageRemediationStatus.InProgress),
        new("مُعالج", DamageRemediationStatus.Completed),
    ];

    [ObservableProperty]
    private IncidentOption? selectedIncident;

    [ObservableProperty]
    private DamageRow? selectedDamage;

    // — نموذج تسجيل/تعديل ضرر —
    [ObservableProperty]
    private string damageType = string.Empty;

    [ObservableProperty]
    private string damageDescription = string.Empty;

    [ObservableProperty]
    private SeverityOption? selectedSeverity;

    [ObservableProperty]
    private string locationDesc = string.Empty;

    [ObservableProperty]
    private Guid? inspectionTeamId;

    [ObservableProperty]
    private string teamName = string.Empty;

    [ObservableProperty]
    private string estInitialCostText = string.Empty;

    [ObservableProperty]
    private string costSource = string.Empty;

    [ObservableProperty]
    private string requiredAction = string.Empty;

    [ObservableProperty]
    private RemediationOption? selectedRemediation;

    [ObservableProperty]
    private string inspectedAtText = string.Empty;

    /// <summary>ضرر التعديل المفتوح — فارغ = وضع التسجيل.</summary>
    [ObservableProperty]
    private Guid? editingDamageId;

    public bool IsEditingDamage => EditingDamageId.HasValue;

    public string DamageFormTitle => IsEditingDamage ? "تعديل ضرر (مقيّد إذا اُعتمدت تكلفته)" : "تسجيل ضرر جديد";

    // — حقول اعتماد التكلفة النهائية —
    [ObservableProperty]
    private string finalCostText = string.Empty;

    [ObservableProperty]
    private string finalCostSourceText = string.Empty;

    partial void OnSelectedIncidentChanged(IncidentOption? value) => _ = LoadDamagesAsync();

    partial void OnEditingDamageIdChanged(Guid? value) => OnPropertyChanged(nameof(DamageFormTitle));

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
            var incidents = await _incidents.ListAsync(actor.Id);

            IncidentOptions.Clear();
            foreach (var incident in incidents)
            {
                IncidentOptions.Add(new IncidentOption(incident.Id, incident.ReferenceNo, incident.Title));
            }

            var teams = await _teams.ListAsync(actor.Id);
            TeamOptions.Clear();
            foreach (var team in teams)
            {
                TeamOptions.Add(new DamageTeamOption(team.Id, team.NameAr, team.Code));
            }

            SetBlocked(string.Empty);
            SelectedIncident ??= IncidentOptions.FirstOrDefault();
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.list", ex);
            SetError("تعذّر تحميل الحوادث — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }

        await LoadDamagesAsync();
    }

    [RelayCommand]
    private async Task SaveDamageAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(DamageType))
        {
            SetError("نوع الضرر شرط.");
            return;
        }

        if (string.IsNullOrWhiteSpace(DamageDescription))
        {
            SetError("وصف الضرر شرط (بلاه لا يُحفظ البلاغ — قاعدة التحقق).");
            return;
        }

        if (SelectedSeverity is null)
        {
            SetError("اختر خطورة الضرر من القائمة.");
            return;
        }

        decimal? estInitialCost = null;
        if (!string.IsNullOrWhiteSpace(EstInitialCostText))
        {
            if (!decimal.TryParse(
                    EstInitialCostText.Trim(),
                    NumberStyles.Number,
                    CultureInfo.InvariantCulture,
                    out var parsed))
            {
                SetError("التكلفة التقديرية الأولى رقم.");
                return;
            }

            estInitialCost = parsed;
        }

        DateTimeOffset? inspectedAt = null;
        if (!string.IsNullOrWhiteSpace(InspectedAtText))
        {
            if (!DateTimeOffset.TryParse(
                    InspectedAtText.Trim(),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsedAt))
            {
                SetError("تاريخ المعاينة بتنسيق صحيح (مثال: 2025-01-15 14:30).");
                return;
            }

            inspectedAt = parsedAt;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var damageTypeText = DamageType.Trim();
            var description = DamageDescription.Trim();
            var location = string.IsNullOrWhiteSpace(LocationDesc) ? null : LocationDesc.Trim();
            var team = string.IsNullOrWhiteSpace(TeamName) ? null : TeamName.Trim();
            var costSource = string.IsNullOrWhiteSpace(CostSource) ? null : CostSource.Trim();
            var action = string.IsNullOrWhiteSpace(RequiredAction) ? null : RequiredAction.Trim();

            var saved = EditingDamageId is Guid editingId
                ? await _damages.UpdateAsync(
                    actor.Id, editingId, damageTypeText, description, SelectedSeverity.Value,
                    location, InspectionTeamId, estInitialCost, costSource, action,
                    SelectedRemediation?.Status ?? DamageRemediationStatus.Open)
                : await _damages.RecordAsync(
                    actor.Id, SelectedIncident.Id, damageTypeText, description, SelectedSeverity.Value,
                    location, null, null, inspectedAt ?? DateTimeOffset.UtcNow, InspectionTeamId, team, estInitialCost, costSource, action);

            SetStatus(EditingDamageId is null
                ? $"سُجِّل الضرر {saved.ReferenceNo} — «{saved.DamageType}»."
                : $"حُفظ تعديل الضرر {saved.ReferenceNo}.");

            EditingDamageId = null;
            ClearDamageForm();

            await LoadDamagesAsync();
            SelectedDamage = Damages.FirstOrDefault(d => d.Id == saved.Id);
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
            ActionFailedLog(_logger, "damage.save", ex);
            SetError("تعذّر حفظ الضرر — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BeginEditDamage()
    {
        if (SelectedDamage is null)
        {
            SetError("اختر ضرراً من القائمة لتعديله.");
            return;
        }

        ClearMessages();
        EditingDamageId = SelectedDamage.Id;
        DamageType = SelectedDamage.DamageType;
        DamageDescription = SelectedDamage.Description;
        SelectedSeverity = SeverityOptions.FirstOrDefault(s => s.Value == SelectedDamage.Severity);
        LocationDesc = SelectedDamage.LocationDesc ?? string.Empty;
        InspectionTeamId = SelectedDamage.InspectionTeamId;
        TeamName = SelectedDamage.TeamName ?? string.Empty;
        EstInitialCostText = SelectedDamage.EstInitialCost?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        CostSource = SelectedDamage.CostSource ?? string.Empty;
        RequiredAction = SelectedDamage.RequiredAction ?? string.Empty;
        SelectedRemediation = RemediationOptions.FirstOrDefault(r => r.Status == SelectedDamage.RemediationStatus);
        InspectedAtText = SelectedDamage.InspectedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    }

    [RelayCommand]
    private void CancelDamageEdit()
    {
        EditingDamageId = null;
        ClearDamageForm();
        ClearMessages();
    }

    [RelayCommand]
    private async Task ApproveCostAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedDamage is null)
        {
            return;
        }

        if (!decimal.TryParse(
                FinalCostText.Trim(),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var finalCost))
        {
            SetError("التكلفة النهائية رقم — أدخلها قبل الاعتماد.");
            return;
        }

        if (string.IsNullOrWhiteSpace(FinalCostSourceText))
        {
            SetError("مصدر التكلفة النهائية شرط (يقفل الضرر ويُدوَّن في التدقيق).");
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var approved = await _damages.ApproveCostAsync(
                actor.Id, SelectedDamage.Id, finalCost, FinalCostSourceText.Trim());

            SetStatus($"اُعتمدت التكلفة النهائية للضرر {approved.ReferenceNo}: {approved.EstFinalCost}.");
            FinalCostText = string.Empty;
            FinalCostSourceText = string.Empty;

            await LoadDamagesAsync();
            SelectedDamage = Damages.FirstOrDefault(d => d.Id == approved.Id);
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
            ActionFailedLog(_logger, "damage.approve_cost", ex);
            SetError("تعذّر اعتماد التكلفة — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ArchiveDamageAsync()
    {
        if (SelectedDamage is null)
        {
            return;
        }

        if (!ConfirmDialog.Ask("تأكيد أرشفة الضرر",
            $"هل أنت متأكد من أرشفة الضرر «{SelectedDamage.ReferenceNo}»؟",
            detail: "الأرشفة لا تُحذف السجل جسدياً (R-07) لكنها تغلق التعديل عليه."))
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
            var archived = await _damages.ArchiveAsync(actor.Id, SelectedDamage.Id);

            SetStatus($"أُرشف الضرر {archived.ReferenceNo} — يبقى في السجل (لا حذف جسدي R-07).");

            await LoadDamagesAsync();
            SelectedDamage = null;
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
            ActionFailedLog(_logger, "damage.archive", ex);
            SetError("تعذّر الأرشفة — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadDamagesAsync()
    {
        var actor = _session.Current;
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var damages = await _damages.ListForIncidentAsync(actor.Id, SelectedIncident.Id);

            Damages.Clear();
            foreach (var damage in damages)
            {
                Damages.Add(DamageRow.From(damage));
            }

            SetBlocked(string.Empty);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "damage.list", ex);
            SetError("تعذّر تحميل أضرار الحادث — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ClearDamageForm()
    {
        DamageType = string.Empty;
        DamageDescription = string.Empty;
        SelectedSeverity = null;
        LocationDesc = string.Empty;
        InspectionTeamId = null;
        TeamName = string.Empty;
        EstInitialCostText = string.Empty;
        CostSource = string.Empty;
        RequiredAction = string.Empty;
        SelectedRemediation = null;
        InspectedAtText = string.Empty;
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        SetBlocked(_session.IsDemoMode
            ? "وضع العرض: الأضرار متاحة لحساب مصادَق عليه بصلاحيات damage.* فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الأضرار.");
        return null;
    }
}

/// <summary>صف ضرر للعرض — الخطورة والتقديرات وحالة الاعتماد بترجمات عربية.</summary>
public sealed record DamageRow(
    Guid Id,
    string ReferenceNo,
    string DamageType,
    string Description,
    SeverityLevel Severity,
    string? LocationDesc,
    Guid? InspectionTeamId,
    string? InspectionTeamName,
    string? TeamName,
    DateTimeOffset InspectedAt,
    decimal? EstInitialCost,
    decimal? EstFinalCost,
    string? CostSource,
    string? RequiredAction,
    DamageRemediationStatus RemediationStatus,
    bool IsCostApproved)
{
    public static DamageRow From(DamageView damage) =>
        new(
            damage.Id, damage.ReferenceNo, damage.DamageType, damage.Description, damage.Severity,
            damage.LocationDesc, damage.InspectionTeamId, damage.InspectionTeamName, damage.TeamName, damage.InspectedAt,
            damage.EstInitialCost, damage.EstFinalCost, damage.CostSource, damage.RequiredAction,
            damage.RemediationStatus, damage.IsCostApproved);

    public string SeverityAr => Severity switch
    {
        SeverityLevel.Low => "منخفض",
        SeverityLevel.Medium => "متوسط",
        SeverityLevel.High => "عاجل",
        SeverityLevel.Critical => "طارئ",
        _ => Severity.ToString(),
    };

    public string RemediationAr => RemediationStatus switch
    {
        DamageRemediationStatus.Open => "مفتوح",
        DamageRemediationStatus.InProgress => "قيد المعالجة",
        DamageRemediationStatus.Completed => "مُعالج",
        _ => RemediationStatus.ToString(),
    };

    public string LocationLabel => string.IsNullOrWhiteSpace(LocationDesc) ? "بلا موقع موصوف" : LocationDesc;

    public string InspectedLabel => InspectedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string InitialCostLabel => EstInitialCost is null ? "بلا تقدير أولي" : EstInitialCost.Value.ToString("N2", CultureInfo.InvariantCulture);

    public string FinalCostLabel => EstFinalCost is null ? "بلا تكلفة نهائية" : EstFinalCost.Value.ToString("N2", CultureInfo.InvariantCulture);

    public string ApprovalLabel => IsCostApproved ? "التكلفة معتمدة — التعديل مقفل" : "التكلفة غير معتمدة";

    public string TeamLabel => InspectionTeamName ?? TeamName ?? "بلا فريق محدد";
}

/// <summary>خيار فريق للعرض في ComboBox (للأضرار).</summary>
public sealed record DamageTeamOption(Guid Id, string NameAr, string Code);

/// <summary>خيار حالة معالجة الضرر بترجمته العربية.</summary>
public sealed record RemediationOption(string Label, DamageRemediationStatus Status);
