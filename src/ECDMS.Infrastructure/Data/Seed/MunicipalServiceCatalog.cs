using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>الخدمات البلدية الأولية — تُضاف عند أول تشغيل فقط كجدول مرجعي قابل للتهيئة
/// (نفس قرار البذر الموثّق في phase-2/3: لا HasData حتى لا تُمحى تعديلات المشغّل).</summary>
internal static class MunicipalServiceCatalog
{
    /// <summary>(الكود، الاسم العربي، التصنيف).</summary>
    public static readonly (string Code, string NameAr, ServiceCategory Category)[] All =
    [
        ("SVC-ROADS-01", "الطرق والمعابر", ServiceCategory.Roads),
        ("SVC-DRAIN-01", "شبكة الصرف الصحي", ServiceCategory.Drainage),
        ("SVC-WASTE-01", "جمع النفايات", ServiceCategory.Waste),
        ("SVC-PARKS-01", "الحدائق والمسطحات", ServiceCategory.Parks),
        ("SVC-LIGHT-01", "إنارة الشوارع", ServiceCategory.Lighting),
        ("SVC-BUILD-01", "مباني البلدية", ServiceCategory.Buildings),
        ("SVC-WATER-01", "شبكة المياه", ServiceCategory.Other),
    ];
}
