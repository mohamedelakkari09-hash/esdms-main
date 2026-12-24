namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// قائمة مرجعية قابلة للتحرير — docs/phase-0/07 (reference_data):
/// قنوات البلاغ، مصادر البيانات، أنواع التصنيف… كل بند موسوم بنوعه وكوده الفريد داخل النوع.
/// </summary>
public sealed class ReferenceData
{
    public Guid Id { get; set; }

    /// <summary>نوع القائمة (مثل <c>report_channel</c>، <c>source_kind</c>) — جزء من التفرّد.</summary>
    public string Rtype { get; set; } = string.Empty;

    /// <summary>كود فريد داخل النوع.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public string? NameEn { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>ترتيب العرض.</summary>
    public int Sort { get; set; }

    /// <summary>حقول إضافية JSON (بيانات غير مهيكلة) — يُخزَّن كـ jsonb.</summary>
    public string? Extra { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
