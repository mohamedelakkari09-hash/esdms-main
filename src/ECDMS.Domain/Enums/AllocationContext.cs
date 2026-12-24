namespace ECDMS.Domain.Enums;

/// <summary>سياق تخصيص المورد — ي distinguer الاستخدام البلدي اليومي عن الاستخدام في الكوارث (V2 المرحلة الأولى).</summary>
public enum AllocationContext
{
    DailyMunicipal,   // استخدام بلدي عادي (تنظيف شوارع، نقل، إلخ)
    DisasterResponse, // استخدام في الاستجابة للكوارث والأزمات
}
