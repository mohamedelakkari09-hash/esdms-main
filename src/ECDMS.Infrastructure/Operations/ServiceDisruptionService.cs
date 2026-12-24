using System.Text.Json;
using ECDMS.Application.Identity;
using ECDMS.Application.Operations;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Operations;

/// <summary>
/// تنفيذ الخدمات المتأثرة خلف <c>service.manage</c>/<c>service.restore</c> (وثائق 07 ج5):
/// انقطاع مرتبط بحادث؛ الاستعادة تملأ وقت الاستعادة وتغيّر الحالة في معاملة واحدة
/// وتوثّق في التدقيق — وفحص R-02 عند إغلاق الحادث يشترط عدم بقاء انقطاع نشط.
/// </summary>
public sealed class ServiceDisruptionService : IServiceDisruptionService
{
    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public ServiceDisruptionService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<MunicipalServiceOption>> ListServicesAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "service.view", cancellationToken);

        var services = await _dbContext.MunicipalServices
            .AsNoTracking()
            .Where(s => s.IsActive && !s.IsArchived)
            .OrderBy(s => s.Category)
            .ThenBy(s => s.NameAr)
            .ToListAsync(cancellationToken);

        return services
            .Select(s => new MunicipalServiceOption(s.Id, s.Code, s.NameAr, s.Category.ToString()))
            .ToList();
    }

    public async Task<IReadOnlyList<ServiceDisruptionView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);

        var disruptions = await _dbContext.ServiceDisruptions
            .AsNoTracking()
            .Include(d => d.Service)
            .Where(d => d.IncidentId == incidentId)
            .OrderBy(d => d.Status == ServiceDisruptionStatus.Active ? 0 : 1)
            .ThenByDescending(d => d.OutageStart)
            .ToListAsync(cancellationToken);

        return disruptions.Select(ToView).ToList();
    }

    public async Task<ServiceDisruptionView> RecordAsync(
        Guid actorUserId,
        Guid serviceId,
        Guid incidentId,
        string? impactScope,
        string? responsibleUnit,
        string? plannedAction,
        DateTimeOffset outageStart,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "service.manage", cancellationToken);

        // متعقَّب لا NoTracking: حتى يبقى التنقّل Service محمياً لبناء العرض بعد الحفظ.
        var service = await _dbContext.MunicipalServices
            .FirstOrDefaultAsync(s => s.Id == serviceId && !s.IsArchived, cancellationToken)
            ?? throw new DomainException("الخدمة البلدية غير موجودة أو مؤرشفة.");

        var incident = await _dbContext.Incidents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحادث غير موجود أو مؤرشف.");

        var disruption = new ServiceDisruption
        {
            Id = Guid.NewGuid(),
            ServiceId = service.Id,
            Service = service,
            IncidentId = incident.Id,
            ImpactScope = NullIfBlank(impactScope),
            ResponsibleUnit = NullIfBlank(responsibleUnit),
            PlannedAction = NullIfBlank(plannedAction),
            OutageStart = outageStart,
            Status = ServiceDisruptionStatus.Active,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = actorUserId,
        };

        _dbContext.ServiceDisruptions.Add(disruption);

        await _audit.WriteAsync(new AuditEntry(
            "service.disruption_recorded",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "ServiceDisruption",
            disruption.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                Service = service.Code,
                Incident = incident.ReferenceNo,
                disruption.ImpactScope,
            }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(disruption);
    }

    public async Task<ServiceDisruptionView> RestoreAsync(
        Guid actorUserId,
        Guid disruptionId,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "service.restore", cancellationToken);

        var disruption = await _dbContext.ServiceDisruptions
            .Include(d => d.Service)
            .FirstOrDefaultAsync(d => d.Id == disruptionId, cancellationToken)
            ?? throw new DomainException("انقطاع الخدمة غير موجود.");

        if (disruption.Status == ServiceDisruptionStatus.Restored)
        {
            throw new DomainException("هذه الخدمة مستعادة مسبقاً — الاستعادة المكرَّرة مرفوضة.");
        }

        disruption.Status = ServiceDisruptionStatus.Restored;
        disruption.RestoredAt = DateTimeOffset.UtcNow;
        disruption.Notes = NullIfBlank(notes);

        await _audit.WriteAsync(new AuditEntry(
            "service.restored",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "ServiceDisruption",
            disruption.Id.ToString(),
            JsonSerializer.Serialize(new { Status = ServiceDisruptionStatus.Active.ToString() }),
            JsonSerializer.Serialize(new { Status = ServiceDisruptionStatus.Restored.ToString() }),
            NullIfBlank(notes)),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(disruption);
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static ServiceDisruptionView ToView(ServiceDisruption disruption) =>
        new(
            disruption.Id,
            disruption.ServiceId,
            disruption.Service.NameAr,
            disruption.IncidentId,
            disruption.ImpactScope,
            disruption.ResponsibleUnit,
            disruption.PlannedAction,
            disruption.OutageStart,
            disruption.RestoredAt,
            disruption.Status,
            disruption.Notes);

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
