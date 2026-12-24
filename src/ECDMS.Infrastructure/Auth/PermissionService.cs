using ECDMS.Application.Identity;
using ECDMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Auth;

/// <summary>
/// فرض الصلاحيات من قاعدة البيانات (user_roles → role_permissions → permissions)
/// وفق docs/phase-0/08 قسم د: كل رفض يُسجَّل في audit_logs باسم المستخدم والصلاحية.
/// </summary>
public sealed class PermissionService : IPermissionService
{
    private readonly EcdmsDbContext _dbContext;
    private readonly IAuditWriter _audit;

    public PermissionService(EcdmsDbContext dbContext, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<string>> GetPermissionsAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return await QueryPermissionCodesAsync(userId, cancellationToken);
    }

    public async Task<bool> HasAsync(
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);

        return await (
            from ur in _dbContext.UserRoles
            where ur.UserId == userId
            from rp in _dbContext.RolePermissions
            where rp.RoleId == ur.RoleId
            select rp.Permission.Code)
            .AnyAsync(code => code == permissionCode, cancellationToken);
    }

    public async Task EnsureAsync(
        Guid userId,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);

        if (await HasAsync(userId, permissionCode, cancellationToken))
        {
            return;
        }

        var username = await _dbContext.Users
            .Where(u => u.Id == userId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

        await _audit.WriteAsync(new AuditEntry(
            "permission.denied",
            userId,
            username,
            "Permission",
            permissionCode,
            null,
            null,
            $"required:{permissionCode}"),
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        throw new ForbiddenException(
            permissionCode,
            $"ليست لديك صلاحية تنفيذ هذا الإجراء (المطلوبة: {permissionCode}). راجع مسؤول النظام.");
    }

    private async Task<IReadOnlyList<string>> QueryPermissionCodesAsync(Guid userId, CancellationToken cancellationToken)
    {
        var codes = await (
            from ur in _dbContext.UserRoles
            where ur.UserId == userId
            from rp in _dbContext.RolePermissions
            where rp.RoleId == ur.RoleId
            select rp.Permission.Code)
            .Distinct()
            .OrderBy(code => code)
            .ToListAsync(cancellationToken);

        return codes;
    }
}
