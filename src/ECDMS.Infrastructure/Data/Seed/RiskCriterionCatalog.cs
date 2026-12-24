namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// معايير تقييم المخاطر الأولية — معايير موزونة قابلة للتهيئة من شاشة الإعدادات لاحقاً
/// (docs/phase-0/07 أ3: risk_criteria جدول قابل للتهيئة يُبذر لا يُكتب في ترحيل).
/// </summary>
internal static class RiskCriterionCatalog
{
    /// <summary>(الكود، الاسم العربي، الوزن، الدرجة القصوى).</summary>
    public static readonly (string Code, string NameAr, int Weight, int MaxScore)[] All =
    [
        ("population_exposure", "تعرّض السكان", 3, 5),
        ("environmental_impact", "شدة التأثير البيئي", 3, 5),
        ("infra_criticality", "حساسية البنية التحتية", 2, 5),
        ("spread_potential", "احتمال الانتشار", 2, 5),
        ("expected_duration", "المدة المتوقعة", 1, 5),
        ("response_complexity", "تعقيد الاستجابة", 1, 5),
    ];
}
