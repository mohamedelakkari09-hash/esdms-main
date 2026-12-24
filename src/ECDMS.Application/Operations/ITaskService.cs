using ECDMS.Domain.Enums;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Application.Operations;

/// <summary>
/// عقد دورة المهمة (docs/phase-0/04 د و07 ج4): رقم مرجعي TSK-YYYY-NNNN يولّد داخل
/// المعاملة، وكل انتقال يمرّ عبر الجدول النشط status_transition_rules بنطاق task (R-01):
/// من غير مسموح = رفض يعدد المسموح، والإنجاز يتطلب تقريراً، وكل انتقال يكتب سطراً
/// في task_history الإضافة-فقط. إسناد فريق غير متاح = رفض (T-06).
/// </summary>
public interface ITaskService
{
    /// <summary>مهام حادث واحد (الأحدث إنشاءً أولاً) — قراءة خلف <c>incident.view</c>.</summary>
    Task<IReadOnlyList<TaskView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>مهام فريق واحد — قراءة خلف <c>team.view</c>.</summary>
    Task<IReadOnlyList<TaskView>> ListForTeamAsync(
        Guid actorUserId,
        Guid teamId,
        CancellationToken cancellationToken = default);

    /// <summary>مهام موظف واحد (المسؤول فردياً) — قراءة خلف <c>team.view</c>.</summary>
    Task<IReadOnlyList<TaskView>> ListForAssigneeAsync(
        Guid actorUserId,
        Guid assigneeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// إنشاء مهمة لحادث قائم (task.create) برقم فريد؛ الإسناد لفريق غير متاح = رفض
    /// برسالة صريحة (T-06). الحالة تبدأ New وتُسجَّل العملية في التدقيق.
    /// </summary>
    Task<TaskView> CreateAsync(
        Guid actorUserId,
        Guid incidentId,
        string title,
        string? description,
        Guid? teamId,
        Guid? assigneeId,
        TaskPriority priority,
        DateTimeOffset? dueAt,
        string? requirements,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// ينفّذ انتقال حالة واحداً وفق القاعدة النشطة (task.update_status أو صلاحية الهدف):
    /// انتقال غير مسموح جدولياً = رفض، والإنجاز يتطلب تقرير إنجاز (قواعد 04 د).
    /// </summary>
    Task<TaskView> TransitionAsync(
        Guid actorUserId,
        Guid taskId,
        TaskStatus toStatus,
        string? reason,
        string? completionReport,
        CancellationToken cancellationToken = default);

    /// <summary>إسناد مهمة لفريق أو موظف (task.assign) — فريق غير متاح = رفض (T-06).</summary>
    Task<TaskView> AssignAsync(
        Guid actorUserId,
        Guid taskId,
        Guid? teamId,
        Guid? assigneeId,
        CancellationToken cancellationToken = default);

    /// <summary>اعتماد إنجاز مهمة (task.approve) — يوثّق المعتمِد؛ الرفض يعود InProgress بسبب.</summary>
    Task<TaskView> ApproveCompletionAsync(
        Guid actorUserId,
        Guid taskId,
        bool approved,
        string? reason,
        CancellationToken cancellationToken = default);

    /// <summary>مهمة واحدة بسجل انتقالاتها الكامل — قراءة خلف <c>incident.view</c>.</summary>
    Task<TaskView> GetAsync(Guid actorUserId, Guid taskId, CancellationToken cancellationToken = default);
}

/// <summary>صورة مهمة للعرض — الحالة والأولوية والإسناد والإنجاز بترجمات واجهة منفصلة.</summary>
public sealed record TaskView(
    Guid Id,
    string ReferenceNo,
    Guid IncidentId,
    string IncidentReferenceNo,
    string Title,
    string? Description,
    Guid? TeamId,
    string? TeamName,
    Guid? AssigneeId,
    string? AssigneeUsername,
    TaskPriority Priority,
    DateTimeOffset? DueAt,
    TaskStatus Status,
    string? Requirements,
    string? CompletionReport,
    string? DelayReason,
    Guid? ApprovedBy,
    DateTimeOffset? ApprovedAt,
    IReadOnlyList<TaskHistoryView> History);

/// <summary>سطر واحد في سجل انتقالات المهمة — من/إلى والمنفّذ والوقت والسبب.</summary>
public sealed record TaskHistoryView(
    TaskStatus FromStatus,
    TaskStatus ToStatus,
    string? ChangedByUsername,
    DateTimeOffset ChangedAt,
    string? Reason);
