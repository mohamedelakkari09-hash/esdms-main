namespace ECDMS.Application.Risk;

/// <summary>
/// عقد تقييم المخاطر (docs/phase-0/07 أ3 و04 ب — I2): درجات معايير موزونة تُحسب آلياً،
/// والنتيجة اليدوية لا تُقبل بلا سبب تجاوز مكتوب، والتقييم الأحدث يُبطل السابق
/// («آخر تقييم = الأحدث»). التقييم خلف <c>risk.assess</c> والاعتماد خلف <c>risk.approve</c>.
/// </summary>
public interface IRiskAssessmentService
{
    /// <summary>تقييمات حادث واحدة (الأحدث أولاً) — قراءة خلف <c>incident.view</c>.</summary>
    Task<IReadOnlyList<RiskAssessmentView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// ينشئ تقييماً جديداً ويعلّم السابق بائعاً: الدرجات يجب أن تكون من معايير نشطة
    /// ضمن حدودها، والنتيجة الآلية موزونة على 100، واليدوية تتطلب سبب تجاوز.
    /// </summary>
    Task<RiskAssessmentView> AssessAsync(
        Guid actorUserId,
        Guid incidentId,
        string kind,
        IReadOnlyDictionary<string, int> criterionScores,
        int? manualScore,
        string? manualOverrideReason,
        CancellationToken cancellationToken = default);

    /// <summary>يعتمد تقييماً (risk.approve) — الاعتماد مرة واحدة فقط.</summary>
    Task<RiskAssessmentView> ApproveAsync(
        Guid actorUserId,
        Guid assessmentId,
        CancellationToken cancellationToken = default);

    /// <summary>المعايير النشطة وأوزانها لبناء نموذج التقييم (<c>risk.assess</c>).</summary>
    Task<IReadOnlyList<RiskCriterionOption>> GetCriteriaAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);
}

/// <summary>معيار نشط للإدخال: كوده واسمه ووزنه وحدّه الأقصى.</summary>
public sealed record RiskCriterionOption(string Code, string NameAr, int Weight, int MaxScore);

/// <summary>صورة تقييم مخاطر للعرض — بدرجته الآلية واليدوية والمعتمَدة.</summary>
public sealed record RiskAssessmentView(
    Guid Id,
    Guid IncidentId,
    string Kind,
    string CriteriaScoresJson,
    int AutoScore,
    int? ManualScore,
    string? ManualOverrideReason,
    int EffectiveScore,
    Guid AssessedBy,
    DateTimeOffset AssessedAt,
    Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    bool IsStale);
