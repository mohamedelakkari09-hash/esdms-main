using ECDMS.Application.Identity;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// تنفيذ قراءة سجل التدقيق خلف <c>audit.view</c>: فلاتر تركّب كـAND والنتيجة
/// الأحدث أولاً بحد صفحة مقيّد — لا تعديل ولا حذف هنا (الجدول append-only؛
/// الكتابة من <see cref="AuditWriter"/> وحده). الرفض لغير المخول يُدوَّن تدقيقاً.
/// </summary>
public sealed class AuditQueryService : IAuditQueryService
{
    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;

    public AuditQueryService(EcdmsDbContext dbContext, IPermissionService permissions)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    public async Task<IReadOnlyList<AuditLogView>> QueryAsync(
        Guid actorUserId,
        AuditLogFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await _permissions.EnsureAsync(actorUserId, "audit.view", cancellationToken);

        IQueryable<AuditLog> query = _dbContext.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.ActionContains))
        {
            var action = filter.ActionContains.Trim();
            query = query.Where(a => a.Action.Contains(action));
        }

        if (!string.IsNullOrWhiteSpace(filter.UsernameContains))
        {
            var username = filter.UsernameContains.Trim();
            query = query.Where(a => a.Username != null && a.Username.Contains(username));
        }

        if (filter.From is { } from)
        {
            query = query.Where(a => a.At >= from);
        }

        if (filter.To is { } to)
        {
            query = query.Where(a => a.At <= to);
        }

        var rows = await query
            .OrderByDescending(a => a.At)
            .Take(filter.EffectiveLimit)
            .ToListAsync(cancellationToken);

        return rows
            .Select(a => new AuditLogView(
                a.Id, a.At, a.UserId, a.Username, a.Action,
                a.EntityType, a.EntityId, a.Before, a.After, a.Reason))
            .ToList();
    }
}
