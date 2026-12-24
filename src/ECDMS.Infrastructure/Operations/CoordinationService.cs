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
/// تنفيذ التنسيق مع الجهات خلف <c>liaison.*</c> (وثائق 07 ج5 وT-09/T-10): طلب برقم
/// EXT-YYYY-NNNN يولّد داخل المعاملة، بلا جهة = رفض (T-09)، والرد يملأ وقت الرد
/// والملاحظة وتُدوَّن الحالة — والرد على طلب مغلق = رفض (T-10). لا إرسال آلي (D-09).
/// </summary>
public sealed class CoordinationService : ICoordinationService
{
    private const int MinSupportTypeLength = 3;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public CoordinationService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<ExternalOrgOption>> ListOrganizationsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "liaison.view", cancellationToken);

        var orgs = await _dbContext.Organizations
            .AsNoTracking()
            .Where(o => o.Type == OrganizationType.External && !o.IsArchived)
            .OrderBy(o => o.NameAr)
            .ToListAsync(cancellationToken);

        return orgs
            .Select(o => new ExternalOrgOption(o.Id, o.NameAr, o.ContactInfo))
            .ToList();
    }

    public async Task<ExternalOrgOption> CreateOrganizationAsync(
        Guid actorUserId,
        string nameAr,
        string? contactInfo,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "refdata.manage", cancellationToken);

        var normalizedName = (nameAr ?? string.Empty).Trim();
        if (normalizedName.Length < 2)
        {
            throw new DomainException("اسم الجهة مطلوب بوصف واضح (حرفان فأكثر).");
        }

        var duplicate = await _dbContext.Organizations.AnyAsync(
            o => o.NameAr == normalizedName && !o.IsArchived,
            cancellationToken);
        if (duplicate)
        {
            throw new DomainException($"توجد جهة غير مؤرشفة بالاسم «{normalizedName}» — الاسم فريد في الدليل.");
        }

        var organization = new Organization
        {
            Id = Guid.NewGuid(),
            NameAr = normalizedName,
            Type = OrganizationType.External,
            ContactInfo = NullIfBlank(contactInfo),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _dbContext.Organizations.Add(organization);

        await _audit.WriteAsync(new AuditEntry(
            "liaison.org_created",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Organization",
            organization.Id.ToString(),
            null,
            JsonSerializer.Serialize(new { organization.NameAr, organization.ContactInfo }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new ExternalOrgOption(organization.Id, organization.NameAr, organization.ContactInfo);
    }

    public async Task<ExternalOrgOption> UpdateOrganizationAsync(
        Guid actorUserId,
        Guid orgId,
        string nameAr,
        string? contactInfo,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "refdata.manage", cancellationToken);

        var normalizedName = (nameAr ?? string.Empty).Trim();
        if (normalizedName.Length < 2)
        {
            throw new DomainException("اسم الجهة مطلوب بوصف واضح (حرفان فأكثر).");
        }

        var organization = await _dbContext.Organizations
            .FirstOrDefaultAsync(
                o => o.Id == orgId && o.Type == OrganizationType.External && !o.IsArchived,
                cancellationToken)
            ?? throw new DomainException("الجهة غير موجودة في الدليل أو مؤرشفة.");

        var duplicate = await _dbContext.Organizations.AnyAsync(
            o => o.Id != orgId && o.NameAr == normalizedName && !o.IsArchived,
            cancellationToken);
        if (duplicate)
        {
            throw new DomainException($"توجد جهة غير مؤرشفة بالاسم «{normalizedName}» — الاسم فريد في الدليل.");
        }

        var before = JsonSerializer.Serialize(new { organization.NameAr, organization.ContactInfo });

        organization.NameAr = normalizedName;
        organization.ContactInfo = NullIfBlank(contactInfo);

        await _audit.WriteAsync(new AuditEntry(
            "liaison.org_updated",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Organization",
            organization.Id.ToString(),
            before,
            JsonSerializer.Serialize(new { organization.NameAr, organization.ContactInfo }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new ExternalOrgOption(organization.Id, organization.NameAr, organization.ContactInfo);
    }

    public async Task<IReadOnlyList<CoordinationRequestView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "liaison.view", cancellationToken);
        return await ListCoreAsync(
            _dbContext.CoordinationRequests.Where(r => true), cancellationToken);
    }

    public async Task<IReadOnlyList<CoordinationRequestView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "liaison.view", cancellationToken);
        return await ListCoreAsync(
            _dbContext.CoordinationRequests.Where(r => r.IncidentId == incidentId), cancellationToken);
    }

    public async Task<CoordinationRequestView> CreateRequestAsync(
        Guid actorUserId,
        Guid orgId,
        Guid incidentId,
        string supportType,
        string? letterNo,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "liaison.create_request", cancellationToken);

        // T-09: بلا جهة = رفض.
        var org = await _dbContext.Organizations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                o => o.Id == orgId && o.Type == OrganizationType.External && !o.IsArchived,
                cancellationToken)
            ?? throw new DomainException("الجهة الخارجية غير موجودة في الدليل — لا يُفتح طلب بلا جهة (T-09).");

        var normalizedSupportType = (supportType ?? string.Empty).Trim();
        if (normalizedSupportType.Length < MinSupportTypeLength)
        {
            throw new DomainException("نوع الدعم المطلوب مطلوب بوصف واضح.");
        }

        var incident = await _dbContext.Incidents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحادث غير موجود أو مؤرشف.");

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = new ExternalCoordinationRequest
        {
            Id = Guid.NewGuid(),
            OrgId = org.Id,
            IncidentId = incident.Id,
            SupportType = normalizedSupportType,
            LetterNo = NullIfBlank(letterNo),
            ReferredAt = DateTimeOffset.UtcNow,
            Status = CoordinationStatus.Requested,
            RequestedBy = actorUserId,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        request.ReferenceNo = await ReferenceNumberGenerator.NextAsync(
            _dbContext,
            "EXT",
            like => _dbContext.CoordinationRequests.CountAsync(r => r.ReferenceNo.StartsWith(like), cancellationToken),
            cancellationToken);

        _dbContext.CoordinationRequests.Add(request);

        await _audit.WriteAsync(new AuditEntry(
            "liaison.request_created",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "ExternalCoordinationRequest",
            request.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                request.ReferenceNo,
                Org = org.NameAr,
                Incident = incident.ReferenceNo,
                request.SupportType,
            }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await LoadViewAsync(request.Id, cancellationToken);
    }

    public async Task<CoordinationRequestView> RecordResponseAsync(
        Guid actorUserId,
        Guid requestId,
        CoordinationStatus status,
        string? responseNotes,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "liaison.record_response", cancellationToken);

        if (status is not (CoordinationStatus.Received or CoordinationStatus.Declined or CoordinationStatus.Ongoing))
        {
            throw new DomainException(
                "حالة الرد المسجَّلة تأخذ Received أو Declined أو Ongoing فقط — الإغلاق عملية منفصلة.");
        }

        var request = await FindAsync(requestId, cancellationToken);

        // T-10: رد على طلب مغلق = رفض.
        if (request.Status == CoordinationStatus.Closed)
        {
            throw new DomainException("لا يُسجَّل رد على طلب مغلق — أعد فتح مسار تنسيق جديد إن لزم (T-10).");
        }

        if (request.RespondedAt is not null)
        {
            throw new DomainException("هذا الطلب سجَّل رداً مسبقاً — الرد المكرَّر مرفوض (T-10).");
        }

        var before = JsonSerializer.Serialize(new { Status = request.Status.ToString() });

        request.Status = status;
        request.RespondedAt = DateTimeOffset.UtcNow;
        request.ResponseNotes = NullIfBlank(responseNotes);

        await _audit.WriteAsync(new AuditEntry(
            "liaison.response_recorded",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "ExternalCoordinationRequest",
            request.Id.ToString(),
            before,
            JsonSerializer.Serialize(new
            {
                request.ReferenceNo,
                Status = status.ToString(),
            }),
            request.ResponseNotes),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return await LoadViewAsync(request.Id, cancellationToken);
    }

    public async Task<CoordinationRequestView> CloseAsync(
        Guid actorUserId,
        Guid requestId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "liaison.record_response", cancellationToken);

        var normalizedReason = (reason ?? string.Empty).Trim();
        if (normalizedReason.Length == 0)
        {
            throw new DomainException("إغلاق طلب التنسيق يتطلّب سبباً مكتوباً يُدوَّن مع الطلب.");
        }

        var request = await FindAsync(requestId, cancellationToken);

        if (request.Status == CoordinationStatus.Closed)
        {
            throw new DomainException("هذا الطلب مغلق مسبقاً.");
        }

        request.Status = CoordinationStatus.Closed;
        request.ResponseNotes = request.ResponseNotes is null
            ? normalizedReason
            : $"{request.ResponseNotes}\n— الإغلاق: {normalizedReason}";

        await _audit.WriteAsync(new AuditEntry(
            "liaison.request_closed",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "ExternalCoordinationRequest",
            request.Id.ToString(),
            JsonSerializer.Serialize(new { Status = request.Status.ToString() }),
            JsonSerializer.Serialize(new { request.ReferenceNo, Status = CoordinationStatus.Closed.ToString() }),
            normalizedReason),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return await LoadViewAsync(request.Id, cancellationToken);
    }

    private async Task<ExternalCoordinationRequest> FindAsync(Guid requestId, CancellationToken cancellationToken) =>
        await _dbContext.CoordinationRequests
            .FirstOrDefaultAsync(r => r.Id == requestId && !r.IsArchived, cancellationToken)
        ?? throw new DomainException("طلب التنسيق غير موجود أو مؤرشف.");

    private static async Task<IReadOnlyList<CoordinationRequestView>> ListCoreAsync(
        IQueryable<ExternalCoordinationRequest> query,
        CancellationToken cancellationToken)
    {
        var rows = await query
            .AsNoTracking()
            .OrderByDescending(r => r.ReferredAt)
            .Select(r => new
            {
                Request = r,
                OrgName = r.Org.NameAr,
                IncidentRef = r.Incident.ReferenceNo,
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => ToView(row.Request, row.OrgName, row.IncidentRef)).ToList();
    }

    private async Task<CoordinationRequestView> LoadViewAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var row = await _dbContext.CoordinationRequests
            .AsNoTracking()
            .Where(r => r.Id == requestId)
            .Select(r => new
            {
                Request = r,
                OrgName = r.Org.NameAr,
                IncidentRef = r.Incident.ReferenceNo,
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("طلب التنسيق غير موجود أو مؤرشف.");

        return ToView(row.Request, row.OrgName, row.IncidentRef);
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static CoordinationRequestView ToView(
        ExternalCoordinationRequest request,
        string orgName,
        string incidentReferenceNo) =>
        new(
            request.Id,
            request.ReferenceNo,
            request.OrgId,
            orgName,
            request.IncidentId,
            incidentReferenceNo,
            request.SupportType,
            request.LetterNo,
            request.ReferredAt,
            request.RespondedAt,
            request.Status,
            request.ResponseNotes);

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
