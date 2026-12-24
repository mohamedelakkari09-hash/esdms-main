namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// معيار تقييم مخاطر — قابل للتهيئة (docs/phase-0/07 أ3): وزن وحد أقصى لكل معيار،
/// وتُبذر معايير أولية عند أول تشغيل يُعدَّلها المشغّل من شاشة الإعدادات لاحقاً.
/// </summary>
public sealed class RiskCriterion
{
    public Guid Id { get; set; }

    /// <summary>كود ثابت فريد مثل <c>population_exposure</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    /// <summary>الوزن في الحساب الموزون.</summary>
    public int Weight { get; set; } = 1;

    /// <summary>أعلى درجة ممكنة للمعيار.</summary>
    public int MaxScore { get; set; } = 5;

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }
}
