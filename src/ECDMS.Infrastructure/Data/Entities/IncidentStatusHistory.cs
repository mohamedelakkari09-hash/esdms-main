using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// سجل زمني لانتقالات الحادث — docs/phase-0/07 أ2: <b>append-only</b> يُمنع تعديله
/// وحذفه على مستوى التطبيق (نفس حماية audit_logs) وتُفرض صلاحيات قاعدة منفصلة عند النشر.
/// كل انتقال يكتب من/إلى ومستخدم ووقتاً وسبباً وملاحظات (قاعدة R-04).
/// </summary>
public sealed class IncidentStatusHistory
{
    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    public IncidentStatus FromStatus { get; set; }

    public IncidentStatus ToStatus { get; set; }

    /// <summary>المنفّذ — فارغ لانتقال الميلاد النظامي (تحويل البلاغ).</summary>
    public Guid? ChangedBy { get; set; }

    /// <summary>اسم المستخدم وقت التنفيذ — بقاء الأثر حتى لو حُذف المستخدم لاحقاً.</summary>
    public string? ChangedByUsername { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>السبب — إلزامي في الحالات التي تفرضه (R-02/R-03).</summary>
    public string? Reason { get; set; }

    public string? Notes { get; set; }

    public Incident Incident { get; set; } = null!;
}
