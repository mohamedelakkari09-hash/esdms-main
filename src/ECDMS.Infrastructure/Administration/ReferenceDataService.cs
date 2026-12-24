using System.Text.Json;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Administration;

/// <summary>
/// إدارة القوائم المرجعية على قاعدة البيانات: فرض <c>refdata.manage</c> باسم المنفّذ،
/// تفرّد الكود داخل النوع، وحذف جسدي مقتصراً على دور <c>sys_admin</c> بسجل تدقيق
/// (وثائق phase-0/07 بند أ5). التعطيل هو المسار الافتراضي؛ الحذف استثناء مصرّح به.
/// </summary>
public sealed class ReferenceDataService : IReferenceDataService
{
    private const string SysAdminRole = "sys_admin";

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public ReferenceDataService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<string>> GetTypesAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "refdata.manage", cancellationToken);

        return await _dbContext.ReferenceData
            .AsNoTracking()
            .Select(item => item.Rtype)
            .Distinct()
            .OrderBy(rtype => rtype)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ReferenceItem>> GetItemsAsync(
        Guid actorId,
        string? rtype,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "refdata.manage", cancellationToken);

        var query = _dbContext.ReferenceData.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(rtype))
        {
            var normalized = rtype.Trim();
            query = query.Where(item => item.Rtype == normalized);
        }

        var items = await query
            .OrderBy(item => item.Rtype)
            .ThenBy(item => item.Sort)
            .ThenBy(item => item.Code)
            .ToListAsync(cancellationToken);

        return items.Select(ToItem).ToList();
    }

    public async Task<ReferenceItem> AddItemAsync(
        Guid actorId,
        AddReferenceItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _permissions.EnsureAsync(actorId, "refdata.manage", cancellationToken);

        var rtype = (request.Rtype ?? string.Empty).Trim();
        var code = (request.Code ?? string.Empty).Trim().ToLowerInvariant();
        var nameAr = (request.NameAr ?? string.Empty).Trim();

        Validate(rtype, code, nameAr);

        if (await _dbContext.ReferenceData.AnyAsync(
                item => item.Rtype == rtype && item.Code == code, cancellationToken))
        {
            throw new DomainException(
                $"الكود «{code}» موجود ضمن النوع «{rtype}» — كل بند برمز فريد داخل نوعه.");
        }

        var item = new ReferenceData
        {
            Id = Guid.NewGuid(),
            Rtype = rtype,
            Code = code,
            NameAr = nameAr,
            NameEn = string.IsNullOrWhiteSpace(request.NameEn) ? null : request.NameEn.Trim(),
            IsActive = true,
            Sort = request.Sort,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        _dbContext.ReferenceData.Add(item);

        await _audit.WriteAsync(new AuditEntry(
            "refdata.added",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "ReferenceData",
            item.Id.ToString(),
            null,
            JsonSerializer.Serialize(new { item.Rtype, item.Code, item.NameAr, item.Sort }),
            null), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToItem(item);
    }

    public async Task<ReferenceItem> UpdateItemAsync(
        Guid actorId,
        Guid itemId,
        string nameAr,
        string? nameEn,
        int sort,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "refdata.manage", cancellationToken);

        var item = await _dbContext.ReferenceData
            .FirstOrDefaultAsync(x => x.Id == itemId, cancellationToken)
            ?? throw new DomainException("البند المطلوب غير موجود — ربما حُذف.");

        var nextNameAr = (nameAr ?? string.Empty).Trim();
        if (nextNameAr.Length is 0 or > 200)
        {
            throw new DomainException("الاسم العربي مطلوب (بحد أقصى 200 حرفاً).");
        }

        var before = new { item.NameAr, item.NameEn, item.Sort, item.IsActive };

        item.NameAr = nextNameAr;
        item.NameEn = string.IsNullOrWhiteSpace(nameEn) ? null : nameEn.Trim();
        item.Sort = sort;
        item.IsActive = isActive;

        await _audit.WriteAsync(new AuditEntry(
            "refdata.updated",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "ReferenceData",
            item.Id.ToString(),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { item.NameAr, item.NameEn, item.Sort, item.IsActive }),
            null), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToItem(item);
    }

    public async Task DeleteItemAsync(
        Guid actorId,
        Guid itemId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "refdata.manage", cancellationToken);

        var isSysAdmin = await _dbContext.UserRoles
            .AnyAsync(ur => ur.UserId == actorId
                && ur.Role != null && ur.Role.Code == SysAdminRole
                && ur.User != null && !ur.User.IsArchived,
                cancellationToken);

        var item = await _dbContext.ReferenceData
            .FirstOrDefaultAsync(x => x.Id == itemId, cancellationToken)
            ?? throw new DomainException("البند المطلوب غير موجود — ربما حُذف بالفعل.");

        if (!isSysAdmin)
        {
            var denied = $"refdata.delete_denied_required:{SysAdminRole}";
            await _audit.WriteAsync(new AuditEntry(
                "refdata.delete_denied",
                actorId,
                await UsernameOfAsync(actorId, cancellationToken),
                "ReferenceData",
                item.Id.ToString(),
                null,
                null,
                denied), cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            throw new DomainException(
                "الحذف الجسدي لبند مرجعي مقتصراً على دور مسؤول النظام (sys_admin). " +
                "يمكنك تعطيل البند بدل حذفه.");
        }

        var beforeJson = JsonSerializer.Serialize(new
        {
            item.Rtype,
            item.Code,
            item.NameAr,
            item.Sort,
            item.IsActive,
        });

        _dbContext.ReferenceData.Remove(item);

        await _audit.WriteAsync(new AuditEntry(
            "refdata.deleted",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "ReferenceData",
            item.Id.ToString(),
            beforeJson,
            null,
            null), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static void Validate(string rtype, string code, string nameAr)
    {
        if (rtype.Length is 0 or > 64 || rtype.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_')))
        {
            throw new DomainException("نوع القائمة غير صالح: حروف لاتينية وأرقام وشرطة سفلية فقط (بحد أقصى 64).");
        }

        if (code.Length is 0 or > 64 || code.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')))
        {
            throw new DomainException("كود البند غير صالح: حروف لاتينية صغيرة وأرقام و . _ - فقط (بحد أقصى 64).");
        }

        if (nameAr.Length is 0 or > 200)
        {
            throw new DomainException("الاسم العربي مطلوب (بحد أقصى 200 حرفاً).");
        }
    }

    private async Task<string?> UsernameOfAsync(Guid actorId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static ReferenceItem ToItem(ReferenceData item) => new(
        item.Id, item.Rtype, item.Code, item.NameAr, item.NameEn, item.IsActive, item.Sort);
}
