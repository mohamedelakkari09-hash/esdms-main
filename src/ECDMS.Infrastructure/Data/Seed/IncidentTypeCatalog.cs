namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// أنواع الأزمات الأولية — تُضاف عند أول تشغيل فقط كقوائم قابلة للتحرير
/// (نفس قرار البذر الموثّق في phase-2: لا HasData حتى لا تُمحى تعديلات المشغّل).
/// التصنيفات من reference_data (rtype=incident_category).
/// </summary>
internal static class IncidentTypeCatalog
{
    /// <summary>(الكود، الاسم العربي، التصنيف).</summary>
    public static readonly (string Code, string NameAr, string Category)[] All =
    [
        ("flood", "فيضان", "Natural"),
        ("storm", "عاصفة رعدية ورياح", "Natural"),
        ("earthquake", "زلزال", "Natural"),
        ("spill", "تسرّب مادة خطرة", "Environmental"),
        ("water_contamination", "تلوّث مياه", "Environmental"),
        ("soil_contamination", "تلوّث تربة", "Environmental"),
        ("air_pollution", "تلوّث هواء", "Environmental"),
        ("waste_accumulation", "تراكم نفايات", "Environmental"),
        ("road_damage", "أضرار طرق", "Infrastructure"),
        ("drainage_failure", "عطل شبكة تصريف", "Infrastructure"),
        ("multi_hazard", "أزمة متعددة الجوانب", "Multi"),
    ];
}
