using System.Text.Json;
using ECDMS.Application.Identity;
using ECDMS.Application.Notifications;
using ECDMS.Application.Operations;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Operations;

/// <summary>
/// تنفيذ دورة المهمة خلف جدول القواعد النشط <c>status_transition_rules</c> بنطاق task
/// (R-01 نفسها): كل انتقال يتحقق أولاً من إذنه في الجدول ثم يفرض صلاحية القاعدة والسبب
/// حيث تلزمه، ويكتب سطراً في task_history الإضافة-فقط. الإنجاز يتطلب تقريراً (04 د)،
/// وإسناد فريق غير متاح = رفض صريح (T-06)، والأرقام TSK-YYYY-NNNN تُولَّد داخل المعاملة.
/// </summary>
public sealed class TaskService : ITaskService
{
    private const int MinTitleLength = 5;
    private const int MinCompletionReportLength = 10;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;
    private readonly INotificationChannel _notifications;

    public TaskService(
        EcdmsDbContext dbContext,
        IPermissionService permissions,
        IAuditWriter audit,
        INotificationChannel notifications)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
    }

    public async Task<IReadOnlyList<TaskView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);
        return await ListAsync(
            _dbContext.Tasks.Where(t => t.IncidentId == incidentId), cancellationToken);
    }

    public async Task<IReadOnlyList<TaskView>> ListForTeamAsync(
        Guid actorUserId,
        Guid teamId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.view", cancellationToken);
        return await ListAsync(
            _dbContext.Tasks.Where(t => t.TeamId == teamId), cancellationToken);
    }

    public async Task<IReadOnlyList<TaskView>> ListForAssigneeAsync(
        Guid actorUserId,
        Guid assigneeId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.view", cancellationToken);
        return await ListAsync(
            _dbContext.Tasks.Where(t => t.AssigneeId == assigneeId), cancellationToken);
    }

    public async Task<TaskView> CreateAsync(
        Guid actorUserId,
        Guid incidentId,
        string title,
        string? description,
        Guid? teamId,
        Guid? assigneeId,
        TaskPriority priority,
        DateTimeOffset? dueAt,
        string? requirements,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "task.create", cancellationToken);

        var normalizedTitle = (title ?? string.Empty).Trim();
        if (normalizedTitle.Length < MinTitleLength)
        {
            throw new DomainException(
                $"عنوان المهمة مطلوب (بحد أدنى {MinTitleLength} أحرف).");
        }

        var incident = await _dbContext.Incidents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحادث غير موجود أو مؤرشف.");

        if (teamId is { } creationTeam)
        {
            var creationTeamRow = await _dbContext.Teams
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == creationTeam && !t.IsArchived, cancellationToken)
                ?? throw new DomainException("الفريق المحدد غير موجود أو مؤرشف.");

            if (creationTeamRow.Status == TeamStatus.OffDuty)
            {
                throw new DomainException(
                    $"الفريق «{creationTeamRow.NameAr}» خارج الخدمة حالياً — الإسناد مرفوض (T-06).");
            }
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var task = new WorkTask
        {
            Id = Guid.NewGuid(),
            IncidentId = incident.Id,
            Title = normalizedTitle,
            Description = NullIfBlank(description),
            TeamId = teamId,
            AssigneeId = assigneeId,
            Priority = priority,
            DueAt = dueAt,
            Status = TaskStatus.New,
            Requirements = NullIfBlank(requirements),
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = actorUserId,
        };

        task.ReferenceNo = await ReferenceNumberGenerator.NextAsync(
            _dbContext,
            "TSK",
            like => _dbContext.Tasks.CountAsync(t => t.ReferenceNo.StartsWith(like), cancellationToken),
            cancellationToken);

        _dbContext.Tasks.Add(task);

        await _audit.WriteAsync(new AuditEntry(
            "task.created",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Task",
            task.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                task.ReferenceNo,
                task.Title,
                Incident = incident.ReferenceNo,
                task.Priority,
            }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // إشعار المستقبِلين عند الإنشاء بفريق أو موظف (D-09 — داخل التطبيق فقط).
        if (teamId is not null || assigneeId is not null)
        {
            await NotifyAssignmentAsync(task, actorUserId, cancellationToken);
        }

        return await LoadViewAsync(task.Id, cancellationToken);
    }

    public async Task<TaskView> TransitionAsync(
        Guid actorUserId,
        Guid taskId,
        TaskStatus toStatus,
        string? reason,
        string? completionReport,
        CancellationToken cancellationToken = default)
    {
        // أي مُحوِّل يجب أن يرى المهمة أولاً — ثم صلاحية القاعدة المحددة للانتقال نفسه.
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);

        var task = await _dbContext.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId && !t.IsArchived, cancellationToken)
            ?? throw new DomainException("المهمة غير موجودة أو مؤرشفة.");

        var fromStatus = task.Status;
        var fromName = fromStatus.ToString();
        var toName = toStatus.ToString();

        var rule = await _dbContext.StatusTransitionRules
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.IsActive
                    && r.Subject == StatusTransitionRule.TaskSubject
                    && r.FromStatus == fromName
                    && r.ToStatus == toName,
                cancellationToken);

        if (rule is null)
        {
            var allowed = await _dbContext.StatusTransitionRules
                .AsNoTracking()
                .Where(r => r.IsActive
                    && r.Subject == StatusTransitionRule.TaskSubject
                    && r.FromStatus == fromName)
                .Select(r => r.ToStatus)
                .OrderBy(s => s)
                .ToListAsync(cancellationToken);

            throw new DomainException(allowed.Count == 0
                ? $"لا يوجد انتقال مسموح من الحالة «{fromName}» للمهمة (قاعدة R-01)."
                : $"انتقال غير مسموح من «{fromName}» إلى «{toName}» للمهمة (قاعدة R-01). "
                  + $"المسموح حالياً: {string.Join("، ", allowed)}.");
        }

        await _permissions.EnsureAsync(actorUserId, rule.RequiredPermission, cancellationToken);

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (rule.RequiresReason && normalizedReason is null)
        {
            throw new DomainException(
                $"الانتقال من «{fromName}» إلى «{toName}» يتطلب سبباً مكتوباً يُدوَّن في السجل الزمني.");
        }

        var normalizedReport = string.IsNullOrWhiteSpace(completionReport) ? null : completionReport.Trim();

        if (toStatus == TaskStatus.Completed)
        {
            if (normalizedReport is null || normalizedReport.Length < MinCompletionReportLength)
            {
                throw new DomainException(
                    $"إنجاز المهمة يتطلب تقرير إنجاز (بحد أدنى {MinCompletionReportLength} أحرف) — قواعد 04 د.");
            }

            task.CompletionReport = normalizedReport;
        }
        else if (fromStatus == TaskStatus.Completed && toStatus == TaskStatus.InProgress)
        {
            // رفض الاعتماد يُعيد المهمة للعمل — تقرير الإنجاز السابق يبقى للأثر.
            task.ApprovedBy = null;
            task.ApprovedAt = null;
        }

        await ApplyTransitionAsync(task, toStatus, actorUserId, normalizedReason, cancellationToken);

        return await LoadViewAsync(task.Id, cancellationToken);
    }

    public async Task<TaskView> AssignAsync(
        Guid actorUserId,
        Guid taskId,
        Guid? teamId,
        Guid? assigneeId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "task.assign", cancellationToken);

        var task = await _dbContext.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId && !t.IsArchived, cancellationToken)
            ?? throw new DomainException("المهمة غير موجودة أو مؤرشفة.");

        if (teamId is { } team)
        {
            var assignedTeam = await _dbContext.Teams
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == team && !t.IsArchived, cancellationToken)
                ?? throw new DomainException("الفريق المحدد غير موجود أو مؤرشف.");

            // T-06: إسناد فريق غير متاح = رفض صريح برسالة محددة.
            if (assignedTeam.Status == TeamStatus.OffDuty)
            {
                throw new DomainException(
                    $"الفريق «{assignedTeam.NameAr}» خارج الخدمة حالياً — الإسناد مرفوض (T-06).");
            }
        }

        if (assigneeId is { } assignee && !await _dbContext.Users.AnyAsync(
                u => u.Id == assignee, cancellationToken))
        {
            throw new DomainException("الموظف المحدد غير موجود.");
        }

        task.TeamId = teamId;
        task.AssigneeId = assigneeId;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        task.UpdatedBy = actorUserId;

        // الإسناد الأول يقود المهمة New → Assigned عبر الجدول النشط (R-01).
        if (task.Status == TaskStatus.New && teamId is not null)
        {
            await ApplyTransitionAsync(
                task, TaskStatus.Assigned, actorUserId,
                "إسناد الفريق الأولي", cancellationToken);
        }
        else
        {
            await _audit.WriteAsync(new AuditEntry(
                "task.assigned",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "Task",
                task.Id.ToString(),
                null,
                JsonSerializer.Serialize(new { task.TeamId, task.AssigneeId }),
                null),
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        // إشعار أعضاء الفريق والموظف المُسند بالتكليف الجديد (D-09).
        if (teamId is not null || assigneeId is not null)
        {
            await NotifyAssignmentAsync(task, actorUserId, cancellationToken);
        }

        return await LoadViewAsync(task.Id, cancellationToken);
    }

    public async Task<TaskView> ApproveCompletionAsync(
        Guid actorUserId,
        Guid taskId,
        bool approved,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "task.approve", cancellationToken);

        var task = await _dbContext.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId && !t.IsArchived, cancellationToken)
            ?? throw new DomainException("المهمة غير موجودة أو مؤرشفة.");

        if (task.Status != TaskStatus.Completed)
        {
            throw new DomainException("الاعتماد متاح لمهمة منجزة فقط (Completed).");
        }

        if (approved)
        {
            task.ApprovedBy = actorUserId;
            task.ApprovedAt = DateTimeOffset.UtcNow;

            await _audit.WriteAsync(new AuditEntry(
                "task.completion_approved",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "Task",
                task.Id.ToString(),
                null,
                JsonSerializer.Serialize(new { task.ReferenceNo }),
                NullIfBlank(reason)),
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            // رفض الاعتماد: عودة إلى العمل عبر الجدول النشط بسبب إلزامي (قواعد 04 د).
            var normalizedReason = (reason ?? string.Empty).Trim();
            if (normalizedReason.Length == 0)
            {
                throw new DomainException("رفض الاعتماد يتطلّب سبباً مكتوباً يُدوَّن مع المهمة.");
            }

            await EnsureRuleExistsAsync(task.Status, TaskStatus.InProgress, cancellationToken);
            await ApplyTransitionAsync(
                task, TaskStatus.InProgress, actorUserId, normalizedReason, cancellationToken);
        }

        return await LoadViewAsync(task.Id, cancellationToken);
    }

    public async Task<TaskView> GetAsync(
        Guid actorUserId,
        Guid taskId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);
        return await LoadViewAsync(taskId, cancellationToken);
    }

    /// <summary>يطبّق انتقالاً عبر القاعدة النشط ويسجّل سطر التاريخ الإضافة-فقط.</summary>
    private async Task ApplyTransitionAsync(
        WorkTask task,
        TaskStatus toStatus,
        Guid actorUserId,
        string? reason,
        CancellationToken cancellationToken)
    {
        var fromStatus = task.Status;
        task.Status = toStatus;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        task.UpdatedBy = actorUserId;

        _dbContext.TaskHistory.Add(new TaskHistory
        {
            Id = Guid.NewGuid(),
            TaskId = task.Id,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            ChangedBy = actorUserId,
            ChangedByUsername = await UsernameOfAsync(actorUserId, cancellationToken),
            ChangedAt = DateTimeOffset.UtcNow,
            Reason = reason,
        });

        await _audit.WriteAsync(new AuditEntry(
            "task.status_changed",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Task",
            task.Id.ToString(),
            JsonSerializer.Serialize(new { task.ReferenceNo, Status = fromStatus.ToString() }),
            JsonSerializer.Serialize(new { task.ReferenceNo, Status = toStatus.ToString() }),
            reason),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>يتحقق أن قاعدة الانتقال موجودة ونشطة في الجدول (R-01) قبل تطبيقه مباشرة.</summary>
    private async Task EnsureRuleExistsAsync(
        TaskStatus fromStatus,
        TaskStatus toStatus,
        CancellationToken cancellationToken)
    {
        var exists = await _dbContext.StatusTransitionRules.AnyAsync(
            r => r.IsActive
                && r.Subject == StatusTransitionRule.TaskSubject
                && r.FromStatus == fromStatus.ToString()
                && r.ToStatus == toStatus.ToString(),
            cancellationToken);

        if (!exists)
        {
            throw new DomainException(
                $"انتقال غير مسموح من «{fromStatus}» إلى «{toStatus}» للمهمة (قاعدة R-01).");
        }
    }

    private async Task<IReadOnlyList<TaskView>> ListAsync(
        IQueryable<WorkTask> query,
        CancellationToken cancellationToken)
    {
        var rows = await query
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                Task = t,
                IncidentRef = t.Incident.ReferenceNo,
                TeamName = t.Team != null ? t.Team.NameAr : null,
                AssigneeUsername = t.Assignee != null ? t.Assignee.Username : null,
            })
            .ToListAsync(cancellationToken);

        var histories = await LoadHistoriesAsync(rows.Select(r => r.Task.Id).ToList(), cancellationToken);

        return rows.Select(r => ToView(
            r.Task, r.IncidentRef, r.TeamName, r.AssigneeUsername,
            histories.GetValueOrDefault(r.Task.Id, []))).ToList();
    }

    private async Task<TaskView> LoadViewAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var row = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new
            {
                Task = t,
                IncidentRef = t.Incident.ReferenceNo,
                TeamName = t.Team != null ? t.Team.NameAr : null,
                AssigneeUsername = t.Assignee != null ? t.Assignee.Username : null,
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("المهمة غير موجودة أو مؤرشفة.");

        var histories = await LoadHistoriesAsync([taskId], cancellationToken);

        return ToView(
            row.Task, row.IncidentRef, row.TeamName, row.AssigneeUsername,
            histories.GetValueOrDefault(taskId, []));
    }

    private async Task<Dictionary<Guid, IReadOnlyList<TaskHistoryView>>> LoadHistoriesAsync(
        IReadOnlyList<Guid> taskIds,
        CancellationToken cancellationToken)
    {
        var rows = await _dbContext.TaskHistory
            .AsNoTracking()
            .Where(h => taskIds.Contains(h.TaskId))
            .OrderBy(h => h.ChangedAt)
            .Select(h => new
            {
                h.TaskId,
                h.FromStatus,
                h.ToStatus,
                h.ChangedByUsername,
                h.ChangedAt,
                h.Reason,
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.TaskId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<TaskHistoryView>)g
                    .Select(r => new TaskHistoryView(
                        r.FromStatus, r.ToStatus, r.ChangedByUsername, r.ChangedAt, r.Reason))
                    .ToList());
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// إشعار التكليف (D-09): يصلك الموظف المُسند وإن كان فردياً، وإن كان الإسناد
    /// لفريقاً فأعضاء الفريق النشطون — والمُسنِد لا يُنبَّه بنفسه. كل مستقبِل إشعار
    /// واحد في صندوقه لا رسالة جماعية (تصميم notifications في 07 ج5).
    /// </summary>
    private async Task NotifyAssignmentAsync(
        WorkTask task,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var recipients = new HashSet<Guid>();

        if (task.AssigneeId is { } assignee)
        {
            recipients.Add(assignee);
        }

        if (task.TeamId is { } team)
        {
            var members = await _dbContext.TeamMembers
                .AsNoTracking()
                .Where(m => m.TeamId == team && m.AssignedTo == null)
                .Select(m => m.UserId)
                .ToListAsync(cancellationToken);

            foreach (var member in members)
            {
                recipients.Add(member);
            }
        }

        recipients.Remove(actorUserId);
        if (recipients.Count == 0)
        {
            return;
        }

        var dueLabel = task.DueAt is { } due
            ? $" الاستحقاق: {due:yyyy-MM-dd HH:mm}."
            : string.Empty;

        foreach (var recipient in recipients)
        {
            await _notifications.PublishAsync(new NotificationRequest(
                recipient,
                "task.assigned",
                $"مهمة جديدة: {task.ReferenceNo}",
                $"أُسندت المهمة «{task.Title}» إليك.{dueLabel}",
                task.IncidentId,
                task.Id),
                cancellationToken);
        }
    }

    private static TaskView ToView(
        WorkTask task,
        string incidentReferenceNo,
        string? teamName,
        string? assigneeUsername,
        IReadOnlyList<TaskHistoryView> history) =>
        new(
            task.Id,
            task.ReferenceNo,
            task.IncidentId,
            incidentReferenceNo,
            task.Title,
            task.Description,
            task.TeamId,
            teamName,
            task.AssigneeId,
            assigneeUsername,
            task.Priority,
            task.DueAt,
            task.Status,
            task.Requirements,
            task.CompletionReport,
            task.DelayReason,
            task.ApprovedBy,
            task.ApprovedAt,
            history);

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
