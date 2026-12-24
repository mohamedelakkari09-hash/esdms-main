namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// إشعار داخل التطبيق — docs/phase-0/07 (ج5) وقرار D-09: V1 داخل التطبيق فقط
/// خلف <c>INotificationChannel</c> جاهز للتوسّع لاحقاً (بريد/SMS)، بلا إرسال آلي.
/// كل إشعار موجَّه لمستخدم بعينه ومرتبط اختيارياً بحادث أو مهمة ليفتح منهما.
/// </summary>
public sealed class Notification
{
    public Guid Id { get; set; }

    /// <summary>المستقبِل — إشعار لكل مستخدم على حدة (لا إشعار جماعي).</summary>
    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    /// <summary>
    /// نوع الإشعار (مثل <c>task.assigned</c> و<c>task.overdue</c> و<c>incident.closed</c>) —
    /// نص حرّ لتظل الفئات قابلة للتوسّع دون ترحيل.
    /// </summary>
    public string Type { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>نص الإشعار — اختياري بجانب العنوان.</summary>
    public string? Body { get; set; }

    /// <summary>الحادث المرتبط إن وُجد — الرابط اختياري كلاهما (مصدر واحد على الأقل شائع).</summary>
    public Guid? IncidentId { get; set; }

    public Incident? Incident { get; set; }

    /// <summary>المهمة المرتبطة إن وُجدت.</summary>
    public Guid? TaskId { get; set; }

    public WorkTask? Task { get; set; }

    /// <summary>قُرئ أم لا — يحرَّر بالتحديث العادي (جدول إشعارات قابل للتعديل لا append-only).</summary>
    public bool IsRead { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
