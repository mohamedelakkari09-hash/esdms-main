using ECDMS.Application.Identity;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// دورة الجلسة الكاملة عبر <see cref="SessionService"/> فوق مزوّد حقيقي على PostgreSQL:
/// دخول ← جلسة سارية ← تجديد خمول ← خروج مُلغى (سياسة D-12 متحقق منها فعلياً).
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class SessionFlowTests
{
    private readonly EcdmsTestDatabase _database;

    public SessionFlowTests(EcdmsTestDatabase database) => _database = database;

    private SessionService CreateSessionService() => new(
        new LocalIdentityProvider(_database.DbContext, new AuditWriter(_database.DbContext)));

    [DatabaseFact]
    public async Task Full_cycle_login_keepalive_and_logout()
    {
        var session = CreateSessionService();
        var (username, password) = await CreateUserAsync();

        // دخول
        var result = await session.SignInAsync(username, password);
        result.Success.Should().BeTrue();
        session.IsSignedIn.Should().BeTrue();
        session.Current!.Username.Should().Be(username);
        session.Current.Permissions.Should().Contain("report.create");

        // تجديد الخمول: الجلسة تعيد التحقق وتُمدّد
        var alive = await session.KeepAliveAsync();
        alive.Should().BeTrue();
        session.IsSignedIn.Should().BeTrue();

        var token = session.Current!.SessionToken;

        // خروج: الحالة ممحوة والجلسة مُلغى على القاعدة
        await session.SignOutAsync();

        session.Current.Should().BeNull();
        session.IsSignedIn.Should().BeFalse();

        var identity = new LocalIdentityProvider(_database.DbContext, new AuditWriter(_database.DbContext));
        (await identity.ValidateSessionAsync(token)).Should().BeNull("الجلسة ملغاة بعد الخروج");

        var logoutAudited = await _database.DbContext.AuditLogs
            .AnyAsync(a => a.Action == "user.logout");
        logoutAudited.Should().BeTrue("الخروج يُدوَّن في التدقيق");
    }

    [DatabaseFact]
    public async Task Keepalive_clears_session_after_idle_expiry()
    {
        var session = CreateSessionService();
        var (username, password) = await CreateUserAsync();

        (await session.SignInAsync(username, password)).Success.Should().BeTrue();
        var token = session.Current!.SessionToken;

        // نسخة منتهية ببرمجة انتهاء أقدم — تحاكي تجاوز مهلة الخمول.
        var expired = await _database.DbContext.UserSessions
            .FirstAsync(s => s.TokenHash == TokenHash(token));
        expired.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        await _database.DbContext.SaveChangesAsync();
        _database.DbContext.ChangeTracker.Clear();

        var alive = await session.KeepAliveAsync();

        alive.Should().BeFalse();
        session.Current.Should().BeNull("الجلسة المنتهية تُمحى بشفافية وتعيد المستخدم لشاشة الدخول");
        session.IsDemoMode.Should().BeFalse();
    }

    [DatabaseFact]
    public async Task Wrong_credentials_fail_without_opening_a_session()
    {
        var session = CreateSessionService();
        var (username, _) = await CreateUserAsync();

        var result = await session.SignInAsync(username, "not-the-password");

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("غير صحيحة");
        session.Current.Should().BeNull();
        session.IsSignedIn.Should().BeFalse();

        var userId = await _database.DbContext.Users
            .Where(u => u.Username == username).Select(u => u.Id).SingleAsync();
        var sessionsForUser = await _database.DbContext.UserSessions
            .CountAsync(s => s.UserId == userId);
        sessionsForUser.Should().Be(0, "لا تُفتح جلسة لحساب عند فشل الدخول");
    }

    private async Task<(string Username, string Password)> CreateUserAsync()
    {
        var username = "it." + Guid.NewGuid().ToString("N")[..12];
        var password = "Session#Pass2026";
        var user = new ECDMS.Infrastructure.Data.Entities.User
        {
            Id = Guid.NewGuid(),
            Username = username,
            FullName = "مستخدم دورة الجلسة",
            PasswordHash = PasswordHasher.Hash(password),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);

        var roleId = await _database.DbContext.Roles
            .Where(r => r.Code == "reports_officer").Select(r => r.Id).SingleAsync();
        _database.DbContext.UserRoles.Add(new ECDMS.Infrastructure.Data.Entities.UserRole
        {
            UserId = user.Id,
            RoleId = roleId,
            AssignedAt = DateTimeOffset.UtcNow,
        });

        await _database.DbContext.SaveChangesAsync();
        return (username, password);
    }

    /// <summary>هاش الرمز نفسه الذي يستخدمه المزوّد — لانتقاشه في التحديق المباشر.</summary>
    private static string TokenHash(string token) =>
        Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(token)));
}
