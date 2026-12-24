using ECDMS.Application.Identity;
using ECDMS.Infrastructure.Data.Entities;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// تنفيذ قلم التدقيق: يضيف قيداً إلى audit_logs ضمن نفس معاملة الطلب
/// (يستعمل سياق الطلب نفسه ليكون الحفظ ذرياً واحداً).
/// </summary>
public sealed class AuditWriter(EcdmsDbContext dbContext) : IAuditWriter
{
    public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        dbContext.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            At = DateTimeOffset.UtcNow,
            UserId = entry.UserId,
            Username = entry.Username,
            Action = entry.Action,
            EntityType = entry.EntityType,
            EntityId = entry.EntityId,
            Before = entry.BeforeJson,
            After = entry.AfterJson,
            Reason = entry.Reason,
            AppVersion = typeof(AuditWriter).Assembly.GetName().Version?.ToString(3),
        });

        return Task.CompletedTask;
    }
}
