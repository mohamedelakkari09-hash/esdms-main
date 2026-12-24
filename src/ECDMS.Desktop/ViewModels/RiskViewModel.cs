using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Risk;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «تقييم المخاطر» — اختيار حادث فعلي ثم معايير البذر الموزونة في نموذج إدخال،
/// وسجل تقييماته (الأحدث أولاً والبائد موسوم): النتيجة الآلية على 100، واليدوية
/// لا تُحفظ بلا سبب تجاوز، والاعتماد خلف <c>risk.approve</c> مرة واحدة.
/// </summary>
public sealed partial class RiskViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1331, "RiskActionFailed"),
            "Risk assessment action failed: {Action}");

    private readonly IRiskAssessmentService _risk;
    private readonly IIncidentService _incidents;
    private readonly ISessionService _session;
    private readonly ILogger<RiskViewModel> _logger;

    public RiskViewModel(
        IRiskAssessmentService risk,
        IIncidentService incidents,
        ISessionService session,
        ILogger<RiskViewModel> logger)
    {
        _risk = risk ?? throw new ArgumentNullException(nameof(risk));
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Risk;

    public override string Title => "تقييم المخاطر";

    public ObservableCollection<IncidentOption> IncidentOptions { get; } = [];

    public ObservableCollection<CriterionInput> Criteria { get; } = [];

    public ObservableCollection<AssessmentRow> Assessments { get; } = [];

    /// <summary>نوع التقييم المسموح: Initial / Field فقط (يتحقق الخدمة).</summary>
    public IReadOnlyList<string> KindOptions { get; } = ["Initial", "Field"];

    [ObservableProperty]
    private IncidentOption? selectedIncident;

    [ObservableProperty]
    private string selectedKind = "Initial";

    [ObservableProperty]
    private AssessmentRow? selectedAssessment;

    /// <summary>سبب تعذّر تحميل المعايير (لا risk.assess) — منفصل عن رسالة الشاشة.</summary>
    [ObservableProperty]
    private string criteriaBlockedMessage = string.Empty;

    [ObservableProperty]
    private string manualScoreText = string.Empty;

    [ObservableProperty]
    private string manualReason = string.Empty;

    partial void OnSelectedIncidentChanged(IncidentOption? value) => _ = LoadIncidentDataAsync();

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;

        var actor = _session.Current;
        if (actor is null)
        {
            BlockedMessage = _session.IsDemoMode
                ? "وضع العرض: تقييم المخاطر متاح لحساب مصادَق عليه بصلاحية incident.view فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الحوادث.";
            return;
        }

        IsBusy = true;
        try
        {
            var incidents = await _incidents.ListAsync(actor.Id);

            IncidentOptions.Clear();
            foreach (var incident in incidents)
            {
                IncidentOptions.Add(new IncidentOption(
                    incident.Id, incident.ReferenceNo, incident.Title));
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
        finally
        {
            IsBusy = false;
        }

        await LoadIncidentDataAsync();
    }

    /// <summary>يحمّل المعايير والسجل لحادث الاختيار — كل قسم يصرّح بمنعه وحده.</summary>
    private async Task LoadIncidentDataAsync()
    {
        var actor = _session.Current;
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var criteria = await _risk.GetCriteriaAsync(actor.Id);
            Criteria.Clear();
            foreach (var criterion in criteria)
            {
                Criteria.Add(new CriterionInput(criterion));
            }

            CriteriaBlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            CriteriaBlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "risk.criteria", ex);
        }

        try
        {
            var assessments = await _risk.ListForIncidentAsync(actor.Id, SelectedIncident.Id);

            Assessments.Clear();
            foreach (var assessment in assessments)
            {
                Assessments.Add(AssessmentRow.From(assessment));
            }

            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "risk.list", ex);
            ErrorMessage = "تعذّر تحميل سجل التقييمات — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task AssessAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        if (Criteria.Count == 0)
        {
            ErrorMessage = "لا معايير نشطة — راجع إعدادات المخاطر أو صلاحية risk.assess.";
            return;
        }

        var scores = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var input in Criteria)
        {
            if (!int.TryParse(input.ScoreText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var score))
            {
                ErrorMessage = $"درجة المعيار «{input.NameAr}» يجب أن تكون عدداً صحيحاً.";
                return;
            }

            scores[input.Code] = score;
        }

        int? manualScore = null;
        if (!string.IsNullOrWhiteSpace(ManualScoreText))
        {
            if (!int.TryParse(ManualScoreText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var manual))
            {
                ErrorMessage = "النتيجة اليدوية يجب أن تكون عدداً صحيحاً (0 … 100).";
                return;
            }

            manualScore = manual;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;
        try
        {
            var created = await _risk.AssessAsync(
                actor.Id,
                SelectedIncident.Id,
                SelectedKind,
                scores,
                manualScore,
                string.IsNullOrWhiteSpace(ManualReason) ? null : ManualReason);

            StatusMessage =
                $"حُفظ التقييم: الآلية {created.AutoScore} والمعتمَدة {created.EffectiveScore} — والتقييم السابق بائع.";
            ManualScoreText = string.Empty;
            ManualReason = string.Empty;

            var assessments = await _risk.ListForIncidentAsync(actor.Id, SelectedIncident.Id);
            Assessments.Clear();
            foreach (var assessment in assessments)
            {
                Assessments.Add(AssessmentRow.From(assessment));
            }
        }
        catch (ForbiddenException ex)
        {
            CriteriaBlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "risk.assess", ex);
            ErrorMessage = "تعذّر حفظ التقييم — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApproveAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedAssessment is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;
        try
        {
            var approved = await _risk.ApproveAsync(actor.Id, SelectedAssessment.Id);

            StatusMessage = $"اعتُمد التقييم بنتيجة {approved.EffectiveScore} بواسطة حسابك.";
            await LoadAfterApproveAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            CriteriaBlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "risk.approve", ex);
            ErrorMessage = "تعذّر اعتماد التقييم — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAfterApproveAsync(Guid actorId)
    {
        if (SelectedIncident is null)
        {
            return;
        }

        var assessments = await _risk.ListForIncidentAsync(actorId, SelectedIncident.Id);
        var selectedId = SelectedAssessment?.Id;

        Assessments.Clear();
        foreach (var assessment in assessments)
        {
            Assessments.Add(AssessmentRow.From(assessment));
        }

        SelectedAssessment = selectedId is { } id
            ? Assessments.FirstOrDefault(a => a.Id == id)
            : null;
    }

    private AuthenticatedUser? RequireActor()
    {
        if (_session.Current is { } actor)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: إجراءات التقييم متاحة لحساب مصادَق عليه بصلاحيات risk.* فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية تقييم المخاطر.";
        return null;
    }
}

/// <summary>اختيار حادث في الشاشة (رقم + عنوان للعرض).</summary>
public sealed record IncidentOption(Guid Id, string ReferenceNo, string Title)
{
    public string DisplayLabel => $"{ReferenceNo} — {Title}";
}

/// <summary>مُدخل معيار: بياناته الثابتة + درجته النصية القابلة للتحرير.</summary>
public sealed partial class CriterionInput(RiskCriterionOption criterion) : ObservableObject
{
    public string Code => criterion.Code;

    public string NameAr => criterion.NameAr;

    public int Weight => criterion.Weight;

    public int MaxScore => criterion.MaxScore;

    public string WeightLabel => $"الوزن {criterion.Weight} — حتى {criterion.MaxScore}";

    [ObservableProperty]
    private string scoreText = "0";
}

/// <summary>صف تقييم للعرض — النتائج والاعتماد والبائن بالعربية.</summary>
public sealed record AssessmentRow(
    Guid Id,
    string KindAr,
    int AutoScore,
    int? ManualScore,
    int EffectiveScore,
    string AssessedLabel,
    bool IsStale,
    bool IsApproved,
    string StateLabel)
{
    public static AssessmentRow From(RiskAssessmentView assessment) =>
        new(
            assessment.Id,
            assessment.Kind == "Initial" ? "أولي" : "ميداني",
            assessment.AutoScore,
            assessment.ManualScore,
            assessment.EffectiveScore,
            assessment.AssessedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            assessment.IsStale,
            assessment.ApprovedBy is not null,
            assessment.IsStale
                ? "بائد (سبق تقييم أحدث)"
                : assessment.ApprovedBy is not null
                    ? "معتمَد"
                    : "ساري — بانتظار الاعتماد");
}
