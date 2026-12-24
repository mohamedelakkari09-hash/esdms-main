namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// قاعدة انتقال حالة قابلة للتهيئة — docs/phase-0/07 أ2 و04 ب (R-01):
/// الجدول هو المرجع وقت التشغيل؛ تُبذر من مصفوفة Domain المكتوبة عند أول تشغيل
/// (وليس HasData) حتى يبقى للمشغّل حق تعطيل أي انتقال على الشاشة مع تدقيق.
/// </summary>
public sealed class StatusTransitionRule
{
    /// <summary>نطاق القاعدة: دورة الحادث أو دورة المهمة (المرحلة الرابعة) — الفهرس الفريد مركّب.</summary>
    public const string IncidentSubject = "incident";

    /// <summary>نطاق قواعد انتقالات المهمة (subject=task).</summary>
    public const string TaskSubject = "task";

    public Guid Id { get; set; }

    /// <summary>نطاق القاعدة (<see cref="IncidentSubject"/> أو <see cref="TaskSubject"/>).</summary>
    public string Subject { get; set; } = IncidentSubject;

    /// <summary>كود الحالة المصدر (مثال: <c>UnderReview</c>).</summary>
    public string FromStatus { get; set; } = string.Empty;

    /// <summary>كود الحالة الهدف.</summary>
    public string ToStatus { get; set; } = string.Empty;

    /// <summary>الصلاحية المطلوبة للانتقال (مثال: <c>incident.transition</c>).</summary>
    public string RequiredPermission { get; set; } = string.Empty;

    /// <summary>هل الإدخال النصي للسبب إلزامي؟</summary>
    public bool RequiresReason { get; set; }

    /// <summary>فحوصات إضافية (JSONB) — تُفعَّل لاحقاً مع كيانات المهام والخدمات (R-02).</summary>
    public string? RequiredChecksJson { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
}
