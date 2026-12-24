using System.Text.Json;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Administration;

/// <summary>
/// إدارة المستخدمين والأدوار على قاعدة البيانات الحقيقية:
/// فرض <c>user.manage</c> باسم المنفّذ في كل استدعاء (الرفض يُدوَّن في audit_logs)،
/// تحقق صارم من المدخلات عبر <see cref="CredentialsPolicy"/>، وحماية إقفال ذاتي
/// (لا تعطيل آخر مسؤول نظام نشط ولا سلبه الدور الأخير).
/// لا مادة كلمة مرور تغادر هذه الطبقة إطلاقاً: لا في النواتج ولا في التدقيق.
/// </summary>
public sealed class UserAdminService : IUserAdminService
{
    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public UserAdminService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<UserSummary>> GetUsersAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);

        var users = await _dbContext.Users
            .AsNoTracking()
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .OrderBy(u => u.Username)
            .ToListAsync(cancellationToken);

        return users.Select(ToSummary).ToList();
    }

    public async Task<IReadOnlyList<RoleOption>> GetRolesAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);

        var roles = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => !r.IsArchived)
            .OrderBy(r => r.NameAr)
            .Select(r => new
            {
                r.Code,
                r.NameAr,
                r.IsSystem,
                PermissionCount = r.RolePermissions.Count,
                UserCount = r.UserRoles
                    .Count(ur => ur.User != null && !ur.User.IsArchived),
            })
            .ToListAsync(cancellationToken);

        return roles
            .Select(r => new RoleOption(r.Code, r.NameAr, r.IsSystem, r.PermissionCount, r.UserCount))
            .ToList();
    }

    public async Task<UserSummary> CreateUserAsync(
        Guid actorId,
        CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);

        var username = CredentialsPolicy.NormalizeUsername(request.Username);
        CredentialsPolicy.EnsureValidUsername(username);
        CredentialsPolicy.EnsureValidPassword(request.Password);

        var fullName = (request.FullName ?? string.Empty).Trim();
        if (fullName.Length is 0 or > 120)
        {
            throw new DomainException("الاسم الكامل مطلوب (بحد أقصى 120 حرفاً).");
        }

        if (await _dbContext.Users.AnyAsync(u => u.Username == username, cancellationToken))
        {
            throw new DomainException($"اسم المستخدم «{username}» مستخدم لحساب آخر — اختر اسماً مختلفاً.");
        }

        var roleCodes = request.RoleCodes?.Distinct().ToList() ?? [];
        var roles = await ResolveRolesAsync(roleCodes, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = username,
            FullName = fullName,
            PasswordHash = PasswordHasher.Hash(request.Password),
            IsActive = true,
            CreatedAt = now,
            CreatedBy = actorId,
        };

        user.UserRoles = roles.Select(r => new UserRole
        {
            UserId = user.Id,
            RoleId = r.Id,
            AssignedAt = now,
            AssignedBy = actorId,
        }).ToList();

        _dbContext.Users.Add(user);

        await _audit.WriteAsync(new AuditEntry(
            "user.created",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "User",
            user.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                user.Username,
                user.FullName,
                user.IsActive,
                Roles = roleCodes,
            }),
            null), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToSummary(user);
    }

    public async Task<UserSummary> SetActiveAsync(
        Guid actorId,
        Guid userId,
        bool active,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);

        var user = await FindUserAsync(userId, cancellationToken);

        if (actorId == userId && !active)
        {
            throw new DomainException("لا يمكنك تعطيل حسابك أنت — اطلب ذلك من مسؤول نظام آخر.");
        }

        if (!active)
        {
            await EnsureNotLastActiveSysAdminAsync(user, "تعطيل", cancellationToken);
        }

        var before = new { user.IsActive };
        user.IsActive = active;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        user.UpdatedBy = actorId;

        if (!active)
        {
            // تعطيل حساب يُنهي جلساته القائمة فوراً (سياسة الجلسات D-12).
            var sessions = await _dbContext.UserSessions
                .Where(s => s.UserId == user.Id && s.RevokedAt == null)
                .ToListAsync(cancellationToken);
            foreach (var session in sessions)
            {
                session.RevokedAt = DateTimeOffset.UtcNow;
            }
        }

        await _audit.WriteAsync(new AuditEntry(
            active ? "user.activated" : "user.deactivated",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "User",
            user.Id.ToString(),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { user.IsActive }),
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToSummary(user);
    }

    public async Task<UserSummary> SetRolesAsync(
        Guid actorId,
        Guid userId,
        IReadOnlyList<string> roleCodes,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);

        var user = await _dbContext.Users
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainException("المستخدم غير موجود أو حُذف.");

        var requested = roleCodes?.Distinct().ToList() ?? [];
        var roles = await ResolveRolesAsync(requested, cancellationToken);

        var currentCodes = user.UserRoles
            .Select(ur => ur.Role?.Code)
            .Where(code => code is not null)
            .Select(code => code!)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToList();

        var nextCodes = roles.Select(r => r.Code).OrderBy(code => code, StringComparer.Ordinal).ToList();
        if (currentCodes.SequenceEqual(nextCodes, StringComparer.Ordinal))
        {
            return ToSummary(user); // بلا تغيير — لا تدقيق زائف ولا كتابة فارغة
        }

        var removedSysAdmin = currentCodes.Contains(SysAdminRole) && !nextCodes.Contains(SysAdminRole);
        if (removedSysAdmin)
        {
            await EnsureOtherActiveSysAdminAsync(user, cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        var roleIds = roles.Select(r => r.Id).ToHashSet();
        user.UserRoles.RemoveAll(ur => !roleIds.Contains(ur.RoleId));
        foreach (var role in roles)
        {
            if (user.UserRoles.All(ur => ur.RoleId != role.Id))
            {
                user.UserRoles.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id,
                    AssignedAt = now,
                    AssignedBy = actorId,
                });
            }
        }

        user.UpdatedAt = now;
        user.UpdatedBy = actorId;

        await _audit.WriteAsync(new AuditEntry(
            "user.roles_changed",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "User",
            user.Id.ToString(),
            JsonSerializer.Serialize(new { Roles = currentCodes }),
            JsonSerializer.Serialize(new { Roles = nextCodes }),
            null), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToSummary(user);
    }

    public async Task<UserSummary> UnlockAsync(
        Guid actorId,
        Guid userId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);

        var user = await FindUserAsync(userId, cancellationToken);

        var before = new { user.FailedAttempts, user.LockedUntil };
        user.FailedAttempts = 0;
        user.LockedUntil = null;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        user.UpdatedBy = actorId;

        await _audit.WriteAsync(new AuditEntry(
            "user.unlocked",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "User",
            user.Id.ToString(),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { user.FailedAttempts, user.LockedUntil }),
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToSummary(user);
    }

    public async Task<UserSummary> ResetPasswordAsync(
        Guid actorId,
        Guid userId,
        string newPassword,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorId, "user.manage", cancellationToken);
        CredentialsPolicy.EnsureValidPassword(newPassword);

        var user = await FindUserAsync(userId, cancellationToken);

        user.PasswordHash = PasswordHasher.Hash(newPassword);
        user.FailedAttempts = 0;
        user.LockedUntil = null;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        user.UpdatedBy = actorId;

        // إعادة التجزئة تُبطل الجلسات القائمة: كلمة مرور جديدة = جلسات جديدة.
        var sessions = await _dbContext.UserSessions
            .Where(s => s.UserId == user.Id && s.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            session.RevokedAt = DateTimeOffset.UtcNow;
        }

        // تدقيق بلا أي مادة للكلمة — السبب فقط (متطلب 11).
        await _audit.WriteAsync(new AuditEntry(
            "user.password_reset",
            actorId,
            await UsernameOfAsync(actorId, cancellationToken),
            "User",
            user.Id.ToString(),
            null,
            null,
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()), cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        return ToSummary(user);
    }

    private const string SysAdminRole = "sys_admin";

    private async Task<User> FindUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
        ?? throw new DomainException("المستخدم غير موجود أو حُذف.");

    private async Task<List<Role>> ResolveRolesAsync(
        IReadOnlyList<string> roleCodes,
        CancellationToken cancellationToken)
    {
        var roles = await _dbContext.Roles
            .Where(r => !r.IsArchived && roleCodes.Contains(r.Code))
            .ToListAsync(cancellationToken);

        var missing = roleCodes.Except(roles.Select(r => r.Code), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw new DomainException(
                $"أدوار غير موجودة: {string.Join("، ", missing)} — راجع قائمة الأدوار المعتمدة.");
        }

        return roles;
    }

    private async Task EnsureNotLastActiveSysAdminAsync(
        User target,
        string operation,
        CancellationToken cancellationToken)
    {
        if (!target.UserRoles.Any(ur => ur.Role?.Code == SysAdminRole))
        {
            return;
        }

        await EnsureOtherActiveSysAdminAsync(target, cancellationToken, operation);
    }

    private async Task EnsureOtherActiveSysAdminAsync(
        User target,
        CancellationToken cancellationToken,
        string operation = "سحب الدور من")
    {
        var hasOther = await _dbContext.UserRoles
            .AnyAsync(ur => ur.UserId != target.Id
                && ur.User != null && ur.User.IsActive && !ur.User.IsArchived
                && ur.Role != null && ur.Role.Code == SysAdminRole,
                cancellationToken);

        if (!hasOther)
        {
            throw new DomainException(
                $"{operation} آخر مسؤول نظام نشط مرفوض: يجب أن يبقى مسؤول نظام واحد نشط دائماً " +
                "لتفادي إقفال ذاتي للمنظومة (وثائق phase-0/08).");
        }
    }

    private async Task<string?> UsernameOfAsync(Guid actorId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static UserSummary ToSummary(User user) => new(
        user.Id,
        user.Username,
        user.FullName,
        user.IsActive,
        user.IsArchived,
        user.UserRoles
            .Select(ur => ur.Role?.Code)
            .Where(code => code is not null)
            .Select(code => code!)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToList(),
        user.FailedAttempts,
        user.LockedUntil,
        user.LastLoginAt,
        user.CreatedAt);
}
