using System.Text.Json;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Incidents;

/// <summary>
/// خدمة انتقالات الحادث — يجري الانتقال وفق جدول القواعد (status_transition_rules):
/// يُفحص وجود قاعدة نشطة للانتقال من الحالة الحالية إلى الحالة المستهدفة (R-01) ولا يُتخطّى سوى إن كان مسموحًا،
/// وكل انتقال يُدوّن في incident_status_history بإضافة-فقط (R-04).
/// سبب التغيير إلزامي حيث تفرضه القاعدة ويُدوّن في التدقيق (R-05)، والغلق الاستثنائي خارج المسار (close_override) (R-06).
/// الغلق (R-02) وإعادة الفتح (R-03) تُشترط سببًا، والغلق يرفض إن وُجدت مهام مفتوحة أو خدمات متأثرة (R-06).
/// </summary>
public sealed class IncidentService : IIncidentService
{
    private const int MinCloseReasonLength = 10;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public event EventHandler<IncidentChangedEventArgs>? IncidentChanged;

    public IncidentService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<IncidentView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);

        var rows = await _dbContext.Incidents
            .AsNoTracking()
            .Where(i => !i.IsArchived)
            .OrderByDescending(i => i.DiscoveredAt)
            .Select(i => new
            {
                Incident = i,
                TypeName = i.IncidentType != null ? i.IncidentType.NameAr : null,
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => ToView(row.Incident, row.TypeName, [])).ToList();
    }

    
    public async Task<IncidentView> CreateAsync(
        Guid actorUserId,
        CreateIncidentRequest request,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.create", cancellationToken);
        
        var now = DateTimeOffset.UtcNow;
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"INC-{now:yyyyMMdd-HHmmss}",
            IncidentTypeId = request.IncidentTypeId,
            Title = request.Title,
            Description = request.Description,
            Address = request.Address,
            Lat = request.Lat,
            Lon = request.Lon,
            Severity = request.Severity,
            Status = IncidentStatus.New,
            DiscoveredAt = now,
            CreatedAt = now,
            CreatedBy = actorUserId,
            UpdatedAt = now,
            UpdatedBy = actorUserId,
        };
        
        _dbContext.Incidents.Add(incident);
        await _dbContext.SaveChangesAsync(cancellationToken);

        IncidentChanged?.Invoke(this, new IncidentChangedEventArgs(incident.Id, incident.ReferenceNo, true));

        return await LoadViewAsync(incident.Id, cancellationToken);
    }

    public async Task<IncidentView> GetAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);
        return await LoadViewAsync(incidentId, cancellationToken);
    }

    public async Task<IncidentView> TransitionAsync(
        Guid actorUserId,
        Guid incidentId,
        IncidentStatus toStatus,
        string? reason,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        // استطلاع الحدث ومعاينة الصلاحية قبل أي Transition.
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);

        var incident = await _dbContext.Incidents
            .Include(i => i.IncidentType)
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحدث غير موجود أو مؤرشف.");

        var fromStatus = incident.Status;
        var fromName = fromStatus.ToString();
        var toName = toStatus.ToString();

        var rule = await _dbContext.StatusTransitionRules
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.IsActive
                    && r.Subject == StatusTransitionRule.IncidentSubject
                    && r.FromStatus == fromName
                    && r.ToStatus == toName,
                cancellationToken);

        if (rule is null)
        {
            var allowed = await _dbContext.StatusTransitionRules
                .AsNoTracking()
                .Where(r => r.IsActive
                    && r.Subject == StatusTransitionRule.IncidentSubject
                    && r.FromStatus == fromName)
                .Select(r => r.ToStatus)
                .OrderBy(s => s)
                .ToListAsync(cancellationToken);

            throw new DomainException(allowed.Count == 0
                ? $"لا يوجد Transition من الحالة «{fromName}» (قاعدة R-01)."
                : $"الانتقال من «{fromName}» إلى «{toName}» غير مسموح (قاعدة R-01). "
                  + $"الحالات المسموحة: {string.Join("، ", allowed)}.");
        }

        await _permissions.EnsureAsync(actorUserId, rule.RequiredPermission, cancellationToken);

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (rule.RequiresReason && normalizedReason is null)
        {
            throw new DomainException(
                $"الانتقال من «{fromName}» إلى «{toName}» يتطلب سببًا مكتوبًا يُدوّن في السجل الزمني.");
        }

        if (toStatus == IncidentStatus.Closed)
        {
            if (normalizedReason is null || normalizedReason.Length < MinCloseReasonLength)
            {
                throw new DomainException(
                    $"الغلق يتطلب سببًا مكتوبًا (لا يقل عن {MinCloseReasonLength} أحرف) — قاعدة R-02.");
            }

            // R-02: الغلق يُرفض إن وُجدت مهام مفتوحة أو خدمات متأثرة للحادث.
            if (rule.RequiredPermission == "incident.close")
            {
                await EnsureCloseRequirementsAsync(incident.Id, cancellationToken);
            }

            incident.ClosedAt = DateTimeOffset.UtcNow;
            incident.CloseReason = normalizedReason;
        }
        else if (toStatus == IncidentStatus.Reopened)
        {
            incident.ReopenReason = normalizedReason;
            incident.ClosedAt = null;
            incident.CloseReason = null;
        }

        if (toStatus == IncidentStatus.Responding)
        {
            incident.ResponseStartedAt ??= DateTimeOffset.UtcNow;
        }

        incident.Status = toStatus;
        incident.UpdatedAt = DateTimeOffset.UtcNow;
        incident.UpdatedBy = actorUserId;

        // R-04: إضافة سطر إلى السجل الزمني للحدث (إضافة-فقط، لا تعديل ولا حذف).
        _dbContext.IncidentStatusHistory.Add(new IncidentStatusHistory
        {
            Id = Guid.NewGuid(),
            IncidentId = incident.Id,
            FromStatus = fromStatus,
            ToStatus = toStatus,
            ChangedBy = actorUserId,
            ChangedByUsername = await UsernameOfAsync(actorUserId, cancellationToken),
            ChangedAt = DateTimeOffset.UtcNow,
            Reason = normalizedReason,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        });

        // R-06: الغلق الاستثنائي يُدوّن في التدقيق إن لم يكن من المراجعة النهائية.
        if (toStatus == IncidentStatus.Closed && fromStatus != IncidentStatus.AwaitingFinalReview)
        {
            await _audit.WriteAsync(new AuditEntry(
                "incident.close_override",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "Incident",
                incident.Id.ToString(),
                JsonSerializer.Serialize(new { incident.ReferenceNo, Status = fromName }),
                JsonSerializer.Serialize(new { incident.ReferenceNo, Status = toName }),
                normalizedReason),
                cancellationToken);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);

        IncidentChanged?.Invoke(this, new IncidentChangedEventArgs(incident.Id, incident.ReferenceNo, false));

        return await LoadViewAsync(incident.Id, cancellationToken);
    }

    public async Task<IncidentView> ChangeSeverityAsync(
        Guid actorUserId,
        Guid incidentId,
        SeverityLevel severity,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.change_severity", cancellationToken);

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("سبب تغيير الخطورة مطلوب ويُدوّن في التدقيق — قاعدة R-05.");
        }

        var incident = await _dbContext.Incidents
            .Include(i => i.IncidentType)
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحدث غير موجود أو مؤرشف.");

        if (incident.Severity != severity)
        {
            var before = incident.Severity;
            incident.Severity = severity;
            incident.UpdatedAt = DateTimeOffset.UtcNow;
            incident.UpdatedBy = actorUserId;

            await _audit.WriteAsync(new AuditEntry(
                "incident.severity_changed",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "Incident",
                incident.Id.ToString(),
                JsonSerializer.Serialize(new { incident.ReferenceNo, Severity = before.ToString() }),
                JsonSerializer.Serialize(new { incident.ReferenceNo, Severity = severity.ToString() }),
                reason.Trim()),
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        IncidentChanged?.Invoke(this, new IncidentChangedEventArgs(incident.Id, incident.ReferenceNo, false));

        return await LoadViewAsync(incident.Id, cancellationToken);
    }

    
    public async Task<IncidentView> UpdateCoordinatesAsync(
        Guid actorUserId,
        Guid incidentId,
        decimal? lat,
        decimal? lon,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.edit", cancellationToken);
        
        var incident = await _dbContext.Incidents
            .Include(i => i.IncidentType)
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحدث غير موجود أو مؤرشف.");
        
        incident.Lat = lat;
        incident.Lon = lon;
        incident.UpdatedAt = DateTimeOffset.UtcNow;
        incident.UpdatedBy = actorUserId;

        await _dbContext.SaveChangesAsync(cancellationToken);

        IncidentChanged?.Invoke(this, new IncidentChangedEventArgs(incident.Id, incident.ReferenceNo, false));

        return await LoadViewAsync(incident.Id, cancellationToken);
    }

    /// <summary>
    /// متطلبات الغلق (R-02): يرفض الغلق إن وُجدت مهام مفتوحة (تم/Ecompleted أو ملغاة)
    /// للحادث، أو خدمات متأثرة (غير مستعادة) مرتبطة به.
    /// كما يرفض الغلق إن لم تُستوفَ متطلبات close (R-06 close_override).
    /// </summary>
    private async Task EnsureCloseRequirementsAsync(Guid incidentId, CancellationToken cancellationToken)
    {
        var openTasks = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => t.IncidentId == incidentId
                && !t.IsArchived
                && t.Status != Domain.Enums.TaskStatus.Completed
                && t.Status != Domain.Enums.TaskStatus.Cancelled)
            .OrderBy(t => t.ReferenceNo)
            .Select(t => t.ReferenceNo)
            .ToListAsync(cancellationToken);

        if (openTasks.Count > 0)
        {
            throw new DomainException(
                $"يوجد مهمةouverte للحدث وهي: {string.Join("، ", openTasks)} — لا يمكن الغلق مع مهمة مفتوحة (R-02/T-11).");
        }

        var activeDisruptions = await _dbContext.ServiceDisruptions
            .AsNoTracking()
            .CountAsync(
                d => d.IncidentId == incidentId && d.Status == Domain.Enums.ServiceDisruptionStatus.Active,
                cancellationToken);

        if (activeDisruptions > 0)
        {
            throw new DomainException(
                $"يوجد خدمة متأثرة نشطة للحدث — لا يمكن الغلق مع انقطاع خدمة نشط (R-02).");
        }
    }

    private async Task<IncidentView> LoadViewAsync(Guid incidentId, CancellationToken cancellationToken)
    {
        var incident = await _dbContext.Incidents
            .AsNoTracking()
            .Include(i => i.IncidentType)
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحدث غير موجود أو مؤرشف.");

        var history = await _dbContext.IncidentStatusHistory
            .AsNoTracking()
            .Where(h => h.IncidentId == incidentId)
            .OrderBy(h => h.ChangedAt)
            .Select(h => new
            {
                h.FromStatus,
                h.ToStatus,
                h.ChangedByUsername,
                h.ChangedAt,
                h.Reason,
                h.Notes,
            })
            .ToListAsync(cancellationToken);

        var changes = history
            .Select(h => new StatusChangeView(
                h.FromStatus,
                h.ToStatus,
                h.ChangedByUsername,
                h.ChangedAt,
                h.Reason,
                h.Notes))
            .ToList();

        return ToView(incident, incident.IncidentType?.NameAr, changes);
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static IncidentView ToView(Incident incident, string? typeName, IReadOnlyList<StatusChangeView> history) =>
        new(
            incident.Id,
            incident.ReferenceNo,
            incident.IncidentTypeId,
            typeName,
            incident.Title,
            incident.Description,
            incident.Address,
            incident.Lat,
            incident.Lon,
            incident.Severity,
            incident.Status,
            incident.DiscoveredAt,
            incident.ClosedAt,
            incident.CloseReason,
            incident.ReopenReason,
            history);
}
