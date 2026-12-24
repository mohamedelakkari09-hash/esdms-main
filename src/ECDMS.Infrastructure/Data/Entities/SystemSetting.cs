namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// إعداد تشغيل قابل للتهيئة — docs/phase-0/07 (ج5) <c>system_settings</c>:
/// مفتاح فريد + قيمة JSONB + حساسية + من/متى عدّلها. القيم الافتراضية تُبذر
/// وقت التشغيل من الكتالوج (لا HasData) حتى يبقى للمشغّل حق تعديلها بتدقيق كامل.
/// </summary>
public sealed class SystemSetting
{
    public Guid Id { get; set; }

    /// <summary>مفتاح فريد مثل <c>alerts.overdue_hours</c> أو <c>attachments.max_mb</c>.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>القيمة بصيغة JSON (jsonb) — نص/رقم/منطقية/كائن كلها مسموحة حسب المفتاح.</summary>
    public string ValueJson { get; set; } = "null";

    /// <summary>قيمة حساسة (كلمات مرور قنوات مثلاً) — لا تُعرض نصّها في الشاشة.</summary>
    public bool IsSensitive { get; set; }

    /// <summary>وصف عربي للمشغّل يظهر في شاشة الإعدادات.</summary>
    public string? DescriptionAr { get; set; }

    /// <summary>من عدّل القيمة الأخيرة — فارغ للقيم المزروعة الأصلية.</summary>
    public Guid? UpdatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>وقت آخر تعديل — يبدأ كوقت الإنشاء.</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
