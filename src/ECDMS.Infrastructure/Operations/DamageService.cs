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
/// تنفيذ تسجيل الأضرار خلف <c>damage.*</c> (وثائق 07 ج3 وT-04): حادث واحد يحمل عدة
/// أضرار بتقديرات مختلفة؛ الرقم DMG-YYYY-NNNN يولّد داخل المعاملة. اعتماد التكلفة
/// النهائية يقفل التعديل والأرشفة — لا حذف جسدي (أرشفة R-07 فقط).
/// </summary>
public sealed class DamageService : IDamageService
{
    private const int MinDescriptionLength = 10;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public DamageService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<DamageView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);

        var damages = await _dbContext.DamageAssessments
            .AsNoTracking()
            .Include(d => d.InspectionTeam)
            .Where(d => d.IncidentId == incidentId)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(cancellationToken);

        return damages.Select(ToView).ToList();
    }

    public async Task<DamageView> RecordAsync(
        Guid actorUserId,
        Guid incidentId,
        string damageType,
        string description,
        SeverityLevel severity,
        string? locationDesc,
        decimal? lat,
        decimal? lon,
        DateTimeOffset inspectedAt,
        Guid? inspectionTeamId,
        string? teamName,
        decimal? estInitialCost,
        string? costSource,
        string? requiredAction,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "damage.record", cancellationToken);

        EnsureValid(damageType, description, estInitialCost);
        EnsureValidCoordinates(lat, lon);

        var incident = await _dbContext.Incidents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحادث غير موجود أو مؤرشف.");

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var damage = new DamageAssessment
        {
            Id = Guid.NewGuid(),
            IncidentId = incident.Id,
            DamageType = damageType.Trim(),
            Description = description.Trim(),
            Severity = severity,
            LocationDesc = NullIfBlank(locationDesc),
            Lat = lat,
            Lon = lon,
            InspectedAt = inspectedAt,
            InspectionTeamId = inspectionTeamId,
            TeamName = NullIfBlank(teamName),
            EstInitialCost = estInitialCost,
            CostSource = NullIfBlank(costSource),
            RequiredAction = NullIfBlank(requiredAction),
            RemediationStatus = DamageRemediationStatus.Open,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = actorUserId,
        };

        damage.ReferenceNo = await ReferenceNumberGenerator.NextAsync(
            _dbContext,
            "DMG",
            like => _dbContext.DamageAssessments.CountAsync(d => d.ReferenceNo.StartsWith(like), cancellationToken),
            cancellationToken);

        _dbContext.DamageAssessments.Add(damage);

        await _audit.WriteAsync(new AuditEntry(
            "damage.recorded",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "DamageAssessment",
            damage.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                damage.ReferenceNo,
                Incident = incident.ReferenceNo,
                damage.DamageType,
                damage.EstInitialCost,
            }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ToView(damage);
    }

    public async Task<DamageView> UpdateAsync(
        Guid actorUserId,
        Guid damageId,
        string damageType,
        string description,
        SeverityLevel severity,
        string? locationDesc,
        Guid? inspectionTeamId,
        decimal? estInitialCost,
        string? costSource,
        string? requiredAction,
        DamageRemediationStatus remediationStatus,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "damage.edit", cancellationToken);

        EnsureValid(damageType, description, estInitialCost);

        var damage = await FindAsync(damageId, cancellationToken);

        // T-04: تعديل ضرر اُعتمدت تكلفته النهائية = محظور.
        if (damage.IsCostApproved)
        {
            throw new DomainException(
                "الضرر الذي اُعتمدت تكلفته النهائية مقيّد — لا يُعدَّل ولا يُحذف (T-04).");
        }

        var before = JsonSerializer.Serialize(new
        {
            damage.DamageType,
            damage.Description,
            damage.Severity,
            damage.EstInitialCost,
            damage.InspectionTeamId,
        });

        damage.DamageType = damageType.Trim();
        damage.Description = description.Trim();
        damage.Severity = severity;
        damage.LocationDesc = NullIfBlank(locationDesc);
        damage.InspectionTeamId = inspectionTeamId;
        damage.EstInitialCost = estInitialCost;
        damage.CostSource = NullIfBlank(costSource);
        damage.RequiredAction = NullIfBlank(requiredAction);
        damage.RemediationStatus = remediationStatus;
        damage.UpdatedAt = DateTimeOffset.UtcNow;
        damage.UpdatedBy = actorUserId;

        await _audit.WriteAsync(new AuditEntry(
            "damage.updated",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "DamageAssessment",
            damage.Id.ToString(),
            before,
            JsonSerializer.Serialize(new
            {
                damage.DamageType,
                damage.Description,
                damage.Severity,
                damage.EstInitialCost,
                damage.InspectionTeamId,
                RemediationStatus = damage.RemediationStatus.ToString(),
            }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(damage);
    }

    public async Task<DamageView> ApproveCostAsync(
        Guid actorUserId,
        Guid damageId,
        decimal estFinalCost,
        string costSource,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "damage.approve_cost", cancellationToken);

        if (estFinalCost < 0)
        {
            throw new DomainException("التكلفة النهائية لا تكون سالبة.");
        }

        if (string.IsNullOrWhiteSpace(costSource))
        {
            throw new DomainException("اعتماد التكلفة النهائية يوجب تحديد مصدرها.");
        }

        var damage = await FindAsync(damageId, cancellationToken);

        if (damage.IsCostApproved)
        {
            throw new DomainException("تكلفة هذا الضرر معتمَدة مسبقاً — إعادة الاعتماد مرفوضة.");
        }

        damage.EstFinalCost = estFinalCost;
        damage.CostSource = costSource.Trim();
        damage.IsCostApproved = true;
        damage.CostApprovedBy = actorUserId;
        damage.CostApprovedAt = DateTimeOffset.UtcNow;
        damage.UpdatedAt = DateTimeOffset.UtcNow;
        damage.UpdatedBy = actorUserId;

        await _audit.WriteAsync(new AuditEntry(
            "damage.cost_approved",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "DamageAssessment",
            damage.Id.ToString(),
            JsonSerializer.Serialize(new { damage.EstInitialCost, Approved = false }),
            JsonSerializer.Serialize(new { damage.EstFinalCost, Approved = true, Source = damage.CostSource }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(damage);
    }

    public async Task<DamageView> ArchiveAsync(
        Guid actorUserId,
        Guid damageId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "damage.edit", cancellationToken);

        var damage = await FindAsync(damageId, cancellationToken);

        // T-04: حذف/أرشفة ضرر معتمد = محظور.
        if (damage.IsCostApproved)
        {
            throw new DomainException(
                "الضرر الذي اُعتمدت تكلفته النهائية لا يُؤرشف ولا يُحذف (T-04) — ابقَه في السجل.");
        }

        damage.IsArchived = true;
        damage.UpdatedAt = DateTimeOffset.UtcNow;
        damage.UpdatedBy = actorUserId;

        await _audit.WriteAsync(new AuditEntry(
            "damage.archived",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "DamageAssessment",
            damage.Id.ToString(),
            JsonSerializer.Serialize(new { Archived = false }),
            JsonSerializer.Serialize(new { Archived = true, damage.ReferenceNo }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(damage);
    }

    private async Task<DamageAssessment> FindAsync(Guid damageId, CancellationToken cancellationToken) =>
        await _dbContext.DamageAssessments
            .FirstOrDefaultAsync(d => d.Id == damageId && !d.IsArchived, cancellationToken)
        ?? throw new DomainException("الضرر غير موجود أو مؤرشف.");

    private static void EnsureValid(string damageType, string description, decimal? estInitialCost)
    {
        if (string.IsNullOrWhiteSpace(damageType))
        {
            throw new DomainException("نوع الضرر مطلوب.");
        }

        if ((description ?? string.Empty).Trim().Length < MinDescriptionLength)
        {
            throw new DomainException(
                $"وصف الضرر مطلوب (بحد أدنى {MinDescriptionLength} أحرف).");
        }

        if (estInitialCost is < 0)
        {
            throw new DomainException("التقدير المالي الأولي لا يكون سالباً.");
        }
    }

    private static void EnsureValidCoordinates(decimal? lat, decimal? lon)
    {
        if (lat is < -90 or > 90)
        {
            throw new DomainException("خط العرض خارج النطاق المسموح (−90 … 90).");
        }

        if (lon is < -180 or > 180)
        {
            throw new DomainException("خط الطول خارج النطاق المسموح (−180 … 180).");
        }
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static DamageView ToView(DamageAssessment damage) =>
        new(
            damage.Id,
            damage.ReferenceNo,
            damage.IncidentId,
            damage.DamageType,
            damage.LocationDesc,
            damage.Lat,
            damage.Lon,
            damage.Severity,
            damage.InspectedAt,
            damage.InspectionTeamId,
            damage.InspectionTeam?.NameAr,
            damage.TeamName,
            damage.Description,
            damage.EstInitialCost,
            damage.EstFinalCost,
            damage.CostSource,
            damage.RequiredAction,
            damage.RemediationStatus,
            damage.IsCostApproved,
            damage.IsArchived);

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
