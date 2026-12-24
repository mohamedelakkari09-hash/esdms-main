using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// سجل زمني لانتقالات المهمة — <b>append-only</b> بنفس حماية audit_logs و
/// incident_status_history على مستوى التطبيق (نفس السلوك الصاخب عند الخرق).
/// </summary>
public sealed class TaskHistory
{
    public Guid Id { get; set; }

    public Guid TaskId { get; set; }

    public WorkTask Task { get; set; } = null!;

    public TaskStatus FromStatus { get; set; }

    public TaskStatus ToStatus { get; set; }

    /// <summary>المنفّذ.</summary>
    public Guid? ChangedBy { get; set; }

    /// <summary>اسم المستخدم وقت التنفيذ — بقاء الأثر حتى لو حُذف المستخدم لاحقاً.</summary>
    public string? ChangedByUsername { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>السبب — إلزامي في الحالات التي تفرضه الجدول النشط.</summary>
    public string? Reason { get; set; }
}
