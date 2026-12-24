namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// تقييم مخاطر لحادث — docs/phase-0/07 أ3: درجات المعايير (JSONB) ونتيجة آلية محسوبة،
/// ونتيجة يدوية لا تعتمد إلا مع سبب تجاوز مكتوب (توثيق التعديل اليدوي).
/// عند إضافة تقييم أحدث يُعلَّم السابق <c>is_stale=true</c> — «آخر تقييم = الأحدث».
/// </summary>
public sealed class RiskAssessment
{
    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    /// <summary><c>Initial</c> أو <c>Field</c>.</summary>
    public string Kind { get; set; } = "Initial";

    /// <summary>درجات المعايير بصيغة JSON: {"الكود": درجة}.</summary>
    public string CriteriaScoresJson { get; set; } = "{}";

    /// <summary>النتيجة الآلية الموزونة المحسوبة وقت الحفظ.</summary>
    public int AutoScore { get; set; }

    /// <summary>نتيجة المشغّل اليدوية — لا تُقبل بلا <see cref="ManualOverrideReason"/>.</summary>
    public int? ManualScore { get; set; }

    public string? ManualOverrideReason { get; set; }

    public Guid AssessedBy { get; set; }

    public DateTimeOffset AssessedAt { get; set; }

    /// <summary>المعتمِد (risk.approve) — فارغ قبل الاعتماد.</summary>
    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    /// <summary>التقييم البائد بعد ظهور تقييم أحدث.</summary>
    public bool IsStale { get; set; }

    /// <summary>النتيجة المعتمَدة للعرض: اليدوية إن وُجدت وإلا الآلية.</summary>
    public int EffectiveScore => ManualScore ?? AutoScore;

    public Incident Incident { get; set; } = null!;
}
