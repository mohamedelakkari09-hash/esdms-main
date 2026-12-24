using System.Security.Cryptography;
using System.Text;
using ECDMS.Application.Identity;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECDMS.Infrastructure.Auth;

/// <summary>
/// مصادقة محلية بحسابات داخلية — القرار المعتمد D-10 (أ):
/// PBKDF2-SHA256، قفل بعد 5 محاولات فاشلة لمدة 15 دقيقة، وجلسة ببصمة رمز
/// وخطة انتهاء (سياسة الجلسات D-12: خمول 30 دقيقة قابل للنيّاض).
/// كل محاولة (ناجحة أو فاشلة) تُسجَّل في audit_logs.
/// </summary>
public sealed class LocalIdentityProvider : IIdentityProvider
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan SessionIdleTimeout = TimeSpan.FromMinutes(30);

    private readonly EcdmsDbContext _dbContext;
    private readonly IAuditWriter _audit;
    private readonly ILogger<LocalIdentityProvider> _logger;

    private static readonly Action<ILogger, string, Exception?> AuthAttemptLog =
        LoggerMessage.Define<string>(
            LogLevel.Information,
            new EventId(3101, "AuthAttempt"),
            "Authentication attempt for user: {UserName}");

    private static readonly Action<ILogger, string, Exception?> AuthPasswordFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(3102, "AuthPasswordFailed"),
            "Password verification failed for user: {UserName}");

    private static readonly Action<ILogger, string, Exception?> AuthSuccessLog =
        LoggerMessage.Define<string>(
            LogLevel.Information,
            new EventId(3103, "AuthSuccess"),
            "Authentication SUCCESS for user: {UserName}");

    public LocalIdentityProvider(EcdmsDbContext dbContext, IAuditWriter audit)
        : this(dbContext, audit, NullLogger<LocalIdentityProvider>.Instance)
    {
    }

    public LocalIdentityProvider(EcdmsDbContext dbContext, IAuditWriter audit, ILogger<LocalIdentityProvider> logger)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsAvailable => true;

    public string UnavailableReason => string.Empty;

    public async Task<AuthResult> AuthenticateAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        var normalized = (username ?? string.Empty).Trim().ToLowerInvariant();

        AuthAttemptLog(_logger, normalized, null);

        var user = await _dbContext.Users
            .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(u => u.Username == normalized, cancellationToken);

        if (user is null)
        {
            await _audit.WriteAsync(new AuditEntry(
                "user.login_failed", null, normalized, "User", null, null, null, "unknown_user"),
                cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AuthResult.Fail(
                AuthFailureReason.InvalidCredentials,
                "اسم المستخدم أو كلمة المرور غير صحيحة.");
        }

        if (!user.IsActive)
        {
            await _audit.WriteAsync(new AuditEntry(
                "user.login_blocked", user.Id, user.Username, "User", user.Id.ToString(),
                null, null, "inactive_account"),
                cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);
            return AuthResult.Fail(
                AuthFailureReason.InactiveAccount,
                "الحساب معطّل — راجع مسؤول النظام لإعادة تفعيله.");
        }

        var now = DateTimeOffset.UtcNow;

        if (user.LockedUntil is { } lockedUntil && lockedUntil > now)
        {
            var minutes = Math.Max(1, (int)Math.Ceiling((lockedUntil - now).TotalMinutes));
            return AuthResult.Fail(
                AuthFailureReason.AccountLocked,
                $"الحساب مقفل مؤقتاً بعد محاولات دخول فاشلة — أعد المحاولة بعد {minutes} دقيقة.");
        }

        if (!PasswordHasher.Verify(password ?? string.Empty, user.PasswordHash))
        {
            AuthPasswordFailedLog(_logger, normalized, null);
            user.FailedAttempts++;
            if (user.FailedAttempts >= MaxFailedAttempts)
            {
                user.LockedUntil = now.Add(LockoutDuration);
            }

            user.UpdatedAt = now;

            await _audit.WriteAsync(new AuditEntry(
                "user.login_failed", user.Id, user.Username, "User", user.Id.ToString(),
                null, null, $"failed_attempt_{user.FailedAttempts}"),
                cancellationToken);
            await _dbContext.SaveChangesAsync(cancellationToken);

            if (user.LockedUntil is not null)
            {
                return AuthResult.Fail(
                    AuthFailureReason.AccountLocked,
                    $"تم قفل الحساب بعد {MaxFailedAttempts} محاولات دخول فاشلة — أعد المحاولة بعد {(int)LockoutDuration.TotalMinutes} دقيقة.");
            }

            return AuthResult.Fail(
                AuthFailureReason.InvalidCredentials,
                "اسم المستخدم أو كلمة المرور غير صحيحة.");
        }

        // إعادة تجزئة صامتة إن كان المخزَّن أقدم من الإعداد الحالي.
        if (PasswordHasher.NeedsRehash(user.PasswordHash))
        {
            user.PasswordHash = PasswordHasher.Hash(password ?? string.Empty);
        }

        AuthSuccessLog(_logger, normalized, null);
        user.FailedAttempts = 0;
        user.LockedUntil = null;
        user.LastLoginAt = now;
        user.UpdatedAt = now;

        var sessionToken = CreateSessionToken();
        var session = new UserSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = HashToken(sessionToken),
            CreatedAt = now,
            ExpiresAt = now.Add(SessionIdleTimeout),
            LastSeenAt = now,
        };
        _dbContext.UserSessions.Add(session);

        var permissions = await LoadPermissionCodesAsync(user.Id, cancellationToken);
        var roles = user.UserRoles
            .Where(ur => ur.Role is not null)
            .Select(ur => ur.Role!.Code)
            .ToList();

        await _audit.WriteAsync(new AuditEntry(
            "user.login_success", user.Id, user.Username, "User", user.Id.ToString(),
            null, null, null),
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return AuthResult.Ok(new AuthenticatedUser(
            user.Id, user.Username, user.FullName, roles, permissions, sessionToken, session.ExpiresAt));
    }

    public async Task<AuthenticatedUser?> ValidateSessionAsync(
        string sessionToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionToken))
        {
            return null;
        }

        var tokenHash = HashToken(sessionToken);
        var now = DateTimeOffset.UtcNow;

        var session = await _dbContext.UserSessions
            .Include(s => s.User).ThenInclude(u => u!.UserRoles).ThenInclude(ur => ur.Role)
            .FirstOrDefaultAsync(s => s.TokenHash == tokenHash, cancellationToken);

        if (session is null
            || session.RevokedAt is not null
            || session.ExpiresAt <= now
            || session.User is null
            || !session.User.IsActive)
        {
            return null;
        }

        // نيّاض مهلة الخمول (D-12) عند كل تحقق ناجح.
        session.LastSeenAt = now;
        session.ExpiresAt = now.Add(SessionIdleTimeout);

        var permissions = await LoadPermissionCodesAsync(session.UserId, cancellationToken);
        var roles = session.User.UserRoles
            .Where(ur => ur.Role is not null)
            .Select(ur => ur.Role!.Code)
            .ToList();

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new AuthenticatedUser(
            session.User.Id,
            session.User.Username,
            session.User.FullName,
            roles,
            permissions,
            sessionToken,
            session.ExpiresAt);
    }

    public async Task LogoutAsync(
        Guid userId,
        string sessionToken,
        CancellationToken cancellationToken = default)
    {
        var tokenHash = HashToken(sessionToken);
        var session = await _dbContext.UserSessions
            .FirstOrDefaultAsync(s => s.TokenHash == tokenHash, cancellationToken);

        if (session is null || session.RevokedAt is not null)
        {
            return;
        }

        session.RevokedAt = DateTimeOffset.UtcNow;

        await _audit.WriteAsync(new AuditEntry(
            "user.logout", userId, null, "User", userId.ToString(), null, null, null),
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<string>> LoadPermissionCodesAsync(Guid userId, CancellationToken cancellationToken)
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

    private static string CreateSessionToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static string HashToken(string token)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(digest);
    }
}
