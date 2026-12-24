namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// سجل تدقيق — docs/phase-0/07 (audit_logs): <b>append-only</b>.
/// يُمنع التعديل والحذف على مستوى التطبيق في SaveChanges، ويُفرض على مستوى قاعدة
/// بصلاحيات منفصلة في نشر الإنتاج (وثيقة التشغيل).
/// </summary>
public sealed class AuditLog
{
    public Guid Id { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>المنفّذ — فارغ لإجراءات ما قبل الدخول (مثل محاولات الدخول الفاشلة).</summary>
    public Guid? UserId { get; set; }

    /// <summary>اسم المستخدم وقت التنفيذ (لبقية الأثر حتى لو حُذف المستخدم لاحقاً).</summary>
    public string? Username { get; set; }

    /// <summary>الفعل بصيغة <c>entity.action</c> (مثل <c>user.login_failed</c>).</summary>
    public string Action { get; set; } = string.Empty;

    public string? EntityType { get; set; }

    public string? EntityId { get; set; }

    /// <summary>لقطة الحالة قبل/بعد بصيغة JSON — يُخزَّن jsonb.</summary>
    public string? Before { get; set; }

    public string? After { get; set; }

    public string? Reason { get; set; }

    public string? IpAddress { get; set; }

    public string? AppVersion { get; set; }
}
