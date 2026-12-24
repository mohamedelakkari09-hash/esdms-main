using ECDMS.Domain.Enums;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// مهمة استجابة — docs/phase-0/07 (ج4) و04 (د): رقم مرجعي TSK-YYYY-NNNN يولّد داخل المعاملة،
/// وحالة تسير على ماكينة المهام (قواعد 04 د) عبر الجدول النشط status_transition_rules
/// (subject=task — قاعدة R-01 نفسها). الإنجاز يتطلب تقريراً، والاعتماد يوثّق المعتمِد.
/// «الحذف» أرشفة فقط (R-07). الاسم <c>WorkTask</c> لتفادي تصادم اسم <c>Task</c> مع
/// <c>System.Threading.Tasks.Task</c> في كل ملف يستعمل المعاملات.
/// </summary>
public sealed class WorkTask
{
    public Guid Id { get; set; }

    /// <summary>رقم مرجعي فريد مثل <c>TSK-2026-0001</c>.</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    public Guid IncidentId { get; set; }

    public Incident Incident { get; set; } = null!;

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>الفريق المكلّف — إسناد فريق غير متاح = رفض/تحذير حسب القاعدة (T-06).</summary>
    public Guid? TeamId { get; set; }

    public Team? Team { get; set; }

    /// <summary>الموظف المسؤول فردياً — اختياري بجانب الفريق.</summary>
    public Guid? AssigneeId { get; set; }

    public User? Assignee { get; set; }

    public TaskPriority Priority { get; set; } = TaskPriority.Normal;

    public DateTimeOffset? DueAt { get; set; }

    public TaskStatus Status { get; set; } = TaskStatus.New;

    /// <summary>المتطلبات/المعايير المطلوبة لإنجاز المهمة.</summary>
    public string? Requirements { get; set; }

    /// <summary>تقرير الإنجاز — إلزامي للانتقال إلى Completed (قواعد 04 د).</summary>
    public string? CompletionReport { get; set; }

    /// <summary>سبب التأخر عن الاستحقاق — يُملأ مع التنبيهات لاحقاً (D-12).</summary>
    public string? DelayReason { get; set; }

    /// <summary>المعتمِد (task.approve) — فارغ قبل الاعتماد.</summary>
    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public bool IsArchived { get; set; }

    public List<TaskHistory> History { get; set; } = [];

    public List<ResourceAllocation> ResourceAllocations { get; set; } = [];
}
