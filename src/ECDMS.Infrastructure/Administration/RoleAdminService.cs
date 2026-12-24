using System.Text.Json;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Administration;

/// <summary>
/// تحرير مصفوفة الأدوار × الصلاحيات وفق docs/phase-0/08 (د، هـ):
/// قراءة الكتالوج والمنح من القاعدة خلف role.manage في كل استدعاء، واستبدال منح دور واحد
/// بمعاملة واحدة — الفروقات فقط تُطبَّق، وقيد تدقيق واحد role.permissions_changed يحمل
/// قوائم قبل/بعد والسبب (تغيير بلا فرق = بلا قيد).
/// حمايتان مقصودتان هنا لا في الواجهة:
/// 1) الصلاحيات الإدارية (user.manage/role.manage/settings.manage/refdata.manage/demo.seed)
///    لا تُمنح لدور خارج sys_admin و ops_manager (08 ملاحظات ج — «دون مراجعة»).
/// 2) لا يُسحب role.manage عن كل الأدوار دفعة واحدة (يبقى دور واحد حامل لها — إقفال ذاتي
///    غير قابل للعكس).
/// ملاحظة موثّقة: audit.export تمنحها المصفوفة لـ auditor فتتبع صفّها لا ملاحظة «الإدارية».
/// </summary>
public sealed class RoleAdminService : IRoleAdminService
{
    private const string RoleManageCode = "role.manage";

    /// <summary>الصلاحيات الإدارية المقصورة على sys_admin و ops_manager (08 ملاحظات ج).</summary>
    private static readonly string[] AdministrativePermissions =
    [
        "user.manage",
        "role.manage",
        "settings.manage",
        "refdata.manage",
        "demo.seed",
    ];

    /// <summary>الأدوار الاستثنائية التي يُسمح بمنحها الصلاحيات الإدارية.</summary>
    private static readonly string[] AdministrativeExceptionRoles = ["sys_admin", "ops_manager"];

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public RoleAdminService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<RoleMatrix> GetMatrixAsync(Guid actorUserId, CancellationToken cancellationToken = default)
    {
        // القراءة نفسها خلف role.manage: غيابها ForbiddenException مدوَّن في audit_logs
        // (رفض الاستعلام يُبلَّغ في قسم المصفوفة وحده ولا يُسكت الشاشة).
        await _permissions.EnsureAsync(actorUserId, RoleManageCode, cancellationToken);

        var permissionRows = await _dbContext.Permissions
            .AsNoTracking()
            .OrderBy(p => p.Code)
            .Select(p => new { p.Code, p.NameAr })
            .ToListAsync(cancellationToken);

        var permissions = permissionRows
            .Select(p => new PermissionOption(p.Code, p.NameAr, PermissionCatalog.ModuleAr(p.Code)))
            .ToList();

        var roles = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => !r.IsArchived)
            .OrderBy(r => r.NameAr)
            .Select(r => new { r.Id, r.Code, r.NameAr, r.IsSystem })
            .ToListAsync(cancellationToken);

        var grants = await _dbContext.RolePermissions
            .AsNoTracking()
            .Select(rp => new { rp.RoleId, rp.PermissionId })
            .ToListAsync(cancellationToken);

        var codeByPermissionId = await _dbContext.Permissions
            .AsNoTracking()
            .ToDictionaryAsync(p => p.Id, p => p.Code, cancellationToken);

        var codesByRoleId = new Dictionary<Guid, List<string>>();
        foreach (var grant in grants)
        {
            if (!codeByPermissionId.TryGetValue(grant.PermissionId, out var code))
            {
                continue; // مرجع معلّق — لا يُعرض ولا يُمنح.
            }

            if (!codesByRoleId.TryGetValue(grant.RoleId, out var codes))
            {
                codes = [];
                codesByRoleId[grant.RoleId] = codes;
            }

            codes.Add(code);
        }

        var roleRows = roles
            .Select(r =>
            {
                var codes = codesByRoleId.TryGetValue(r.Id, out var list) ? list : [];
                return new RoleGrants(
                    r.Code,
                    r.NameAr,
                    r.IsSystem,
                    codes.OrderBy(c => c, StringComparer.Ordinal).ToArray());
            })
            .ToList();

        return new RoleMatrix(permissions, roleRows);
    }

    public async Task<RoleGrants> SetRolePermissionsAsync(
        Guid actorUserId,
        string roleCode,
        IReadOnlyCollection<string> grantedPermissionCodes,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, RoleManageCode, cancellationToken);

        var normalizedRoleCode = (roleCode ?? string.Empty).Trim();
        var role = await _dbContext.Roles
            .Include(r => r.RolePermissions)
            .FirstOrDefaultAsync(r => r.Code == normalizedRoleCode && !r.IsArchived, cancellationToken)
            ?? throw new DomainException($"دور غير معروف ({normalizedRoleCode}) — راجع قائمة الأدوار المعتمدة.");

        var requested = (grantedPermissionCodes ?? [])
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var catalog = await _dbContext.Permissions
            .ToDictionaryAsync(p => p.Code, p => p.Id, cancellationToken);

        var unknown = requested.Except(catalog.Keys, StringComparer.Ordinal).ToList();
        if (unknown.Count > 0)
        {
            throw new DomainException(
                $"صلاحيات غير معروفة في الكتالوج: {string.Join("، ", unknown)} — راجع الوثيقة 08.");
        }

        var codeById = catalog.ToDictionary(pair => pair.Value, pair => pair.Key);
        var currentIds = role.RolePermissions.Select(rp => rp.PermissionId).ToHashSet();
        var nextIds = requested.Select(code => catalog[code]).ToHashSet();

        var addedIds = nextIds.Except(currentIds).ToList();
        var removedIds = currentIds.Except(nextIds).ToList();

        if (addedIds.Count == 0 && removedIds.Count == 0)
        {
            return CurrentGrants(role, codeById); // تغيير بلا فرق = بلا قيد ولا كتابة.
        }

        // حماية 1: الصلاحيات الإدارية لا تُمنح لدور خارج الاستثناء (08 ملاحظات ج).
        if (!AdministrativeExceptionRoles.Contains(role.Code, StringComparer.Ordinal))
        {
            var adminAdded = requested
                .Where(code => AdministrativePermissions.Contains(code, StringComparer.Ordinal))
                .Where(code => addedIds.Contains(catalog[code]))
                .ToList();

            if (adminAdded.Count > 0)
            {
                throw new DomainException(
                    $"الصلاحيات الإدارية ({string.Join("، ", adminAdded)}) لا تُمنح لدور خارج " +
                    "sys_admin و ops_manager — قيد مراجعة إلزامي (phase-0/08).");
            }
        }

        // حماية 2: لا يُسحب role.manage عن كل الأدوار دفعة واحدة.
        var roleManageId = catalog[RoleManageCode];
        if (removedIds.Contains(roleManageId))
        {
            var otherHolderExists = await _dbContext.RolePermissions
                .AnyAsync(rp => rp.PermissionId == roleManageId
                    && rp.RoleId != role.Id
                    && rp.Role != null && !rp.Role.IsArchived,
                    cancellationToken);

            if (!otherHolderExists)
            {
                throw new DomainException(
                    "لا يُسحب role.manage عن كل الأدوار دفعة واحدة: يجب أن يبقى دور واحد حاملًا لها " +
                    "لتفادي إقفال ذاتي غير قابل للعكس (phase-0/08).");
            }
        }

        var beforeCodes = role.RolePermissions
            .Select(rp => codeById[rp.PermissionId])
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        foreach (var grantRow in role.RolePermissions.Where(rp => removedIds.Contains(rp.PermissionId)).ToList())
        {
            role.RolePermissions.Remove(grantRow);
        }

        foreach (var permissionId in addedIds)
        {
            role.RolePermissions.Add(new RolePermissionGrant
            {
                RoleId = role.Id,
                PermissionId = permissionId,
                GrantedAt = DateTimeOffset.UtcNow,
            });
        }

        var afterCodes = requested.Order(StringComparer.Ordinal).ToArray();
        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        await _audit.WriteAsync(new AuditEntry(
            "role.permissions_changed",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Role",
            role.Id.ToString(),
            JsonSerializer.Serialize(new { Role = role.Code, Permissions = beforeCodes }),
            JsonSerializer.Serialize(new { Role = role.Code, Permissions = afterCodes }),
            normalizedReason),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new RoleGrants(role.Code, role.NameAr, role.IsSystem, afterCodes);
    }

    private static RoleGrants CurrentGrants(Role role, Dictionary<Guid, string> codeById) =>
        new(
            role.Code,
            role.NameAr,
            role.IsSystem,
            role.RolePermissions
                .Select(rp => codeById[rp.PermissionId])
                .OrderBy(c => c, StringComparer.Ordinal)
                .ToArray());

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);
}
