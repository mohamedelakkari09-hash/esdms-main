using System.Text.Json;
using ECDMS.Application.Identity;
using ECDMS.Application.Notifications;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Notifications;

/// <summary>
/// صندوق الإشعارات داخل التطبيق (D-09): قراءة خلف <c>notif.view</c> ومقتصراً على
/// صندوق المستخدم، وتعليم القراءة لا يمسّ إشعاراً خارجه. توليد تنبيهات التأخر
/// مشتق idempotent: مهمة مستحقة متجاوزة تُنبَّه مرة واحدة فقط لكل من ستّته
/// (الموظف المُسند أو أعضاء الفريق النشطون)، ومن عتبة التأخر من إعداد
/// <c>alerts.overdue_hours</c> لا من رقم ثابت في الكود (T-24: مؤشرات من DB).
/// </summary>
public sealed class NotificationService : INotificationService
{
    private const string OverdueType = "task.overdue";
    private const int DefaultOverdueHours = 24;
    private const int MinOverdueHours = 1;
    private const int MaxOverdueHours = 24 * 30;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;

    public NotificationService(EcdmsDbContext dbContext, IPermissionService permissions)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    public async Task<IReadOnlyList<NotificationView>> GetInboxAsync(
        Guid actorUserId,
        bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "notif.view", cancellationToken);

        var query = _dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == actorUserId);

        if (unreadOnly)
        {
            query = query.Where(n => !n.IsRead);
        }

        var items = await query
            .OrderByDescending(n => n.IsRead) // غير المقروء أولاً (تفضيل صندوق قياسي).
            .ThenByDescending(n => n.CreatedAt)
            .ToListAsync(cancellationToken);

        return items
            .Select(n => new NotificationView(
                n.Id,
                n.Type,
                n.Title,
                n.Body,
                n.IncidentId,
                n.Incident?.ReferenceNo,
                n.TaskId,
                n.Task?.ReferenceNo,
                n.IsRead,
                n.CreatedAt))
            .ToList();
    }

    public async Task<int> GetUnreadCountAsync(
        Guid actorUserId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "notif.view", cancellationToken);

        if (userId != actorUserId)
        {
            // عدّاد غير المقروء بيان شخصي — لا يُعرض لغير صاحب الصندوق.
            throw new DomainException("عدّاد غير المقروء متاح لصندوق المستخدم نفسه فقط.");
        }

        return await _dbContext.Notifications
            .CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);
    }

    public async Task<int> GenerateOverdueAlertsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "notif.view", cancellationToken);

        var overdueHours = await ReadOverdueHoursAsync(cancellationToken);
        var threshold = DateTimeOffset.UtcNow.AddHours(-overdueHours);

        // الحالات المفتوحة فقط: المهام المنجزة/الملغاة ليست تأخراً.
        var openStatuses = new[]
        {
            TaskStatus.New,
            TaskStatus.Assigned,
            TaskStatus.InProgress,
            TaskStatus.OnHold,
            TaskStatus.WaitingExternal,
        };

        var candidates = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => !t.IsArchived
                && t.DueAt != null
                && t.DueAt < threshold
                && openStatuses.Contains(t.Status))
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return 0;
        }

        // منع التكرار: تنبيه واحد لكل مهمة مهما قُرئ (لا سيل إشعارات عند كل فتح).
        var candidateIds = candidates.Select(t => t.Id).ToList();
        var alreadyAlerted = (await _dbContext.Notifications
                .AsNoTracking()
                .Where(n => n.Type == OverdueType
                    && n.TaskId != null
                    && candidateIds.Contains(n.TaskId.Value))
                .Select(n => n.TaskId!.Value)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var now = DateTimeOffset.UtcNow;
        var added = 0;

        foreach (var task in candidates)
        {
            if (alreadyAlerted.Contains(task.Id))
            {
                continue;
            }

            var recipients = await ResolveRecipientsAsync(task, cancellationToken);
            foreach (var recipient in recipients)
            {
                _dbContext.Notifications.Add(new Notification
                {
                    Id = Guid.NewGuid(),
                    UserId = recipient,
                    Type = OverdueType,
                    Title = $"تأخرت مهمة: {task.ReferenceNo}",
                    Body = $"تجاوزت المهمة «{task.Title}» موعدها (الاستحقاق: {task.DueAt:yyyy-MM-dd HH:mm}) "
                        + $"دون إنجاز — عتبة التأخر {overdueHours} ساعة من إعداد alerts.overdue_hours.",
                    IncidentId = task.IncidentId,
                    TaskId = task.Id,
                    IsRead = false,
                    CreatedAt = now,
                });
                added++;
            }
        }

        if (added > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return added;
    }

    public async Task MarkReadAsync(
        Guid actorUserId,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "notif.view", cancellationToken);

        var notification = await _dbContext.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == actorUserId, cancellationToken)
            ?? throw new DomainException("الإشعار غير موجود في صندوقك.");

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task MarkAllReadAsync(Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "notif.view", cancellationToken);

        var unread = await _dbContext.Notifications
            .Where(n => n.UserId == actorUserId && !n.IsRead)
            .ToListAsync(cancellationToken);

        if (unread.Count == 0)
        {
            return;
        }

        foreach (var notification in unread)
        {
            notification.IsRead = true;
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// مستقبلو تنبيه التأخر: الموظف المُسند أولاً؛ وإن لم يُسند فردياً فأعضاء الفريق
    /// النشطون — المستخدمون غير النشطين لا يُنبَّهون.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> ResolveRecipientsAsync(
        WorkTask task,
        CancellationToken cancellationToken)
    {
        if (task.AssigneeId is { } assignee)
        {
            var assigneeActive = await _dbContext.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == assignee && u.IsActive, cancellationToken);
            return assigneeActive ? [assignee] : [];
        }

        if (task.TeamId is not { } team)
        {
            return [];
        }

        return await _dbContext.TeamMembers
            .AsNoTracking()
            .Where(m => m.TeamId == team && m.AssignedTo == null)
            .Join(
                _dbContext.Users.Where(u => u.IsActive),
                m => m.UserId,
                u => u.Id,
                (_, u) => u.Id)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    /// <summary>قراءة عتبة التأخر من system_settings مع افتراضي آمن عند غياب/فساد القيمة.</summary>
    private async Task<int> ReadOverdueHoursAsync(CancellationToken cancellationToken)
    {
        var raw = await _dbContext.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "alerts.overdue_hours")
            .Select(s => s.ValueJson)
            .FirstOrDefaultAsync(cancellationToken);

        if (raw is not null && int.TryParse(raw.Trim('"'), out var hours))
        {
            return Math.Clamp(hours, MinOverdueHours, MaxOverdueHours);
        }

        return DefaultOverdueHours;
    }
}
