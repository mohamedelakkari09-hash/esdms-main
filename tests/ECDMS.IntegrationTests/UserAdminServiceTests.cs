using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Administration;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// إدارة المستخدمين على PostgreSQL حقيقي: الإنشاء وفرض الصلاحية والتدقيق
/// وحماية الإقفال الذاتي وإعادة ضبط كلمة المرور — بلا مادة كلمة مرور في أي ناتج.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class UserAdminServiceTests
{
    private readonly EcdmsTestDatabase _database;

    public UserAdminServiceTests(EcdmsTestDatabase database) => _database = database;

    private UserAdminService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private LocalIdentityProvider CreateIdentity() =>
        new(_database.DbContext, new AuditWriter(_database.DbContext));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    [DatabaseFact]
    public async Task Create_user_with_roles_is_listed_and_can_log_in()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var username = "it." + Guid.NewGuid().ToString("N")[..12];
        var password = "Created#Pass2026";

        var created = await service.CreateUserAsync(adminId, new CreateUserRequest(
            username, "مستخدم إنشاء جديد", password, ["viewer", "reports_officer"]));

        created.Username.Should().Be(username);
        created.RoleCodes.Should().BeEquivalentTo(["viewer", "reports_officer"]);
        created.IsActive.Should().BeTrue();

        var listed = (await service.GetUsersAsync(adminId)).Single(u => u.Username == username);
        listed.RoleCodes.Should().BeEquivalentTo(["viewer", "reports_officer"]);
        listed.LastLoginLabel.Should().Be("لم يُسجَّل دخول بعد", "لا اختراع لوقت دخول لم يقع");

        var login = await CreateIdentity().AuthenticateAsync(username, password);
        login.Success.Should().BeTrue();
        login.User!.Roles.Should().BeEquivalentTo(["viewer", "reports_officer"]);
        login.User.Permissions.Should().Contain("report.create");

        // تدقيق الإنشاء: فيه الاسم والأدوار، وفيه لا مادة كلمة المرور إطلاقاً.
        var createdAudit = await _database.DbContext.AuditLogs
            .FirstAsync(a => a.Action == "user.created" && a.EntityId == created.Id.ToString());
        createdAudit.UserId.Should().Be(adminId, "القيد باسم المنفّذ لا باسم المستخدم المُنشأ");
        createdAudit.Before.Should().BeNull();
        createdAudit.After.Should().Contain(username).And.NotContain(password);
    }

    [DatabaseFact]
    public async Task Create_user_rejects_duplicate_username_and_weak_password()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var username = "it." + Guid.NewGuid().ToString("N")[..12];

        await service.CreateUserAsync(adminId, new CreateUserRequest(
            username, "الأول", "First#Pass2026", ["viewer"]));

        var duplicate = async () => await service.CreateUserAsync(adminId, new CreateUserRequest(
            username, "مكرر", "Other#Pass2026", ["viewer"]));
        (await duplicate.Should().ThrowAsync<DomainException>())
            .WithMessage("*مستخدم لحساب آخر*");

        var weakPassword = async () => await service.CreateUserAsync(adminId, new CreateUserRequest(
            "it." + Guid.NewGuid().ToString("N")[..12], "ضعيف", "weak1", ["viewer"]));
        (await weakPassword.Should().ThrowAsync<DomainException>())
            .WithMessage("*كلمة المرور غير صالحة*");

        var badUsername = async () => await service.CreateUserAsync(adminId, new CreateUserRequest(
            "نام_عبري", "اسم عربي", "Valid#Pass2026", ["viewer"]));
        (await badUsername.Should().ThrowAsync<DomainException>())
            .WithMessage("*اسم المستخدم غير صالح*");
    }

    [DatabaseFact]
    public async Task User_management_requires_permission_and_denies_are_audited()
    {
        var service = CreateService();
        var viewerId = await CreateBareUserAsync();

        var read = async () => await service.GetUsersAsync(viewerId);
        var thrown = await read.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("user.manage");

        var write = async () => await service.CreateUserAsync(viewerId, new CreateUserRequest(
            "it." + Guid.NewGuid().ToString("N")[..12], "محاولة", "Valid#Pass2026", ["viewer"]));
        (await write.Should().ThrowAsync<ForbiddenException>()).Which.PermissionCode.Should().Be("user.manage");

        var denials = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied"
                && a.UserId == viewerId
                && a.EntityId == "user.manage");
        denials.Should().Be(2, "كل رفض (قراءة أو كتابة) يُدوَّن باسم المنفّذ والصلاحية");
    }

    [DatabaseFact]
    public async Task Self_deactivation_and_last_sys_admin_changes_are_rejected()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        // 1) تعطيل الذات مرفوض.
        var selfOff = async () => await service.SetActiveAsync(adminId, adminId, false, "self");
        (await selfOff.Should().ThrowAsync<DomainException>()).WithMessage("*لا يمكنك تعطيل حسابك*");

        // 2) سحب sys_admin عن آخر مسؤول نظام نشط مرفوض (حماية إقفال ذاتي).
        var rolesOff = async () => await service.SetRolesAsync(adminId, adminId, ["viewer"]);
        (await rolesOff.Should().ThrowAsync<DomainException>()).WithMessage("*مسؤول نظام واحد نشط*");

        // 3) مع وجود مسؤول نظام ثانٍ، يصبح الإجراء ممكناً — ثم نعيد الحالة كما كانت.
        var secondAdmin = await service.CreateUserAsync(adminId, new CreateUserRequest(
            "it." + Guid.NewGuid().ToString("N")[..12], "مسؤول نظام ثانٍ", "Second#Admin2026", ["sys_admin"]));

        try
        {
            var allowed = await service.SetRolesAsync(adminId, adminId, ["viewer"]);
            allowed.RoleCodes.Should().NotContain("sys_admin");
        }
        finally
        {
            // الاستعادة بصفة المسؤول الثاني لا يزال sys_admin: منفّذ فقد صلاحيته يُرفض
            // (سلوك مقصود يُثبت أن الفرض على المنفّذ لا على الهدف) — فلا يُسمح بتسميع الحالة.
            await service.SetRolesAsync(secondAdmin.Id, adminId, ["sys_admin"]);
            await service.SetActiveAsync(adminId, secondAdmin.Id, false, "تنظيف الاختبار");
        }

        (await service.GetUsersAsync(adminId)).Single(u => u.Id == adminId)
            .RoleCodes.Should().Contain("sys_admin", "الحالة الأصلية مُعاد تأكيد بعد الاختبار");
    }

    [DatabaseFact]
    public async Task Roles_change_is_audited_with_before_and_after_lists()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var userId = await CreateBareUserAsync(roleCode: null);

        await service.SetRolesAsync(adminId, userId, ["viewer"]);
        await service.SetRolesAsync(adminId, userId, ["viewer", "auditor"]);

        var changes = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "user.roles_changed" && a.EntityId == userId.ToString())
            .OrderBy(a => a.At)
            .ToListAsync();

        changes.Should().HaveCount(2, "التغيير الفعلي فقط يُدوَّن — لا كتابة عند التطابق");
        changes[0].After.Should().Contain("viewer").And.NotContain("auditor");
        changes[1].Before.Should().Contain("viewer");
        changes[1].After.Should().Contain("auditor");

        // تغيير بلا فرق حقيقي لا ينتج قيداً.
        await service.SetRolesAsync(adminId, userId, ["viewer", "auditor"]);
        (await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "user.roles_changed" && a.EntityId == userId.ToString()))
            .Should().Be(2);
    }

    [DatabaseFact]
    public async Task Reset_password_unlocks_revokes_sessions_and_leaves_no_password_material()
    {
        var service = CreateService();
        var identity = CreateIdentity();
        var adminId = await AdminIdAsync();

        var username = "it." + Guid.NewGuid().ToString("N")[..12];
        var originalPassword = "Original#Pass2026";
        await service.CreateUserAsync(adminId, new CreateUserRequest(
            username, "مستخدم إعادة الضبط", originalPassword, ["viewer"]));

        var userId = await _database.DbContext.Users
            .Where(u => u.Username == username).Select(u => u.Id).SingleAsync();

        // جلسة سارية ثم قفل بالمحاولات الفاشلة.
        var firstLogin = await identity.AuthenticateAsync(username, originalPassword);
        firstLogin.Success.Should().BeTrue();
        var sessionToken = firstLogin.User!.SessionToken;

        for (var i = 0; i < LocalIdentityProvider.MaxFailedAttempts; i++)
        {
            (await identity.AuthenticateAsync(username, "wrong-password")).Success.Should().BeFalse();
        }

        (await identity.AuthenticateAsync(username, originalPassword)).Reason
            .Should().Be(AuthFailureReason.AccountLocked);

        // إعادة الضبط: تفتح القفل وتُبطل الجلسة القائمة.
        const string newPassword = "Reset#Pass2026";
        await service.ResetPasswordAsync(adminId, userId, newPassword, "إعادة ضبط الاختبار");

        (await identity.ValidateSessionAsync(sessionToken)).Should().BeNull(
            "كلمة مرور جديدة تُبطل جلسات الحساب القائمة");

        var unlocked = await identity.AuthenticateAsync(username, newPassword);
        unlocked.Success.Should().BeTrue("القفل مرفوع بعد إعادة الضبط");
        (await identity.AuthenticateAsync(username, originalPassword)).Success.Should().BeFalse(
            "كلمة المرور القديمة لم تعد صالحة");

        // التدقيق: قيد إعادة الضبط بلا أي مادة كلمة مرور.
        var resetAudit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "user.password_reset" && a.EntityId == userId.ToString())
            .OrderByDescending(a => a.At)
            .FirstAsync();
        resetAudit.Before.Should().BeNull();
        resetAudit.After.Should().BeNull();
        resetAudit.Reason.Should().Contain("إعادة ضبط الاختبار");

        var payloads = await _database.DbContext.AuditLogs
            .Select(a => new { a.Before, a.After, a.Reason })
            .ToListAsync();
        payloads.Should().OnlyContain(p =>
            !(p.Before ?? string.Empty).Contains(newPassword, StringComparison.Ordinal)
            && !(p.After ?? string.Empty).Contains(newPassword, StringComparison.Ordinal)
            && !(p.Reason ?? string.Empty).Contains(newPassword, StringComparison.Ordinal));
    }

    [DatabaseFact]
    public async Task Deactivating_account_revokes_live_sessions()
    {
        var service = CreateService();
        var identity = CreateIdentity();
        var adminId = await AdminIdAsync();

        var username = "it." + Guid.NewGuid().ToString("N")[..12];
        await service.CreateUserAsync(adminId, new CreateUserRequest(
            username, "مستخدم يُعطَّل", "Deactivate#Pass2026", ["viewer"]));

        var userId = await _database.DbContext.Users
            .Where(u => u.Username == username).Select(u => u.Id).SingleAsync();

        var login = await identity.AuthenticateAsync(username, "Deactivate#Pass2026");
        login.Success.Should().BeTrue();

        var deactivated = await service.SetActiveAsync(adminId, userId, false, "تعطيل الاختبار");
        deactivated.IsActive.Should().BeFalse();

        (await identity.ValidateSessionAsync(login.User!.SessionToken)).Should().BeNull(
            "تعطيل الحساب يُنهي جلساته القائمة فوراً");
        (await identity.AuthenticateAsync(username, "Deactivate#Pass2026")).Reason
            .Should().Be(AuthFailureReason.InactiveAccount);

        // لا يترك الاختبار الحساب معطّلاً في قاعدة مشتركة مع صفوف أخرى.
        await service.SetActiveAsync(adminId, userId, true, "تنظيف الاختبار");
    }

    [DatabaseFact]
    public async Task Unlock_clears_failed_counter_so_login_succeeds_again()
    {
        var service = CreateService();
        var identity = CreateIdentity();
        var adminId = await AdminIdAsync();

        var username = "it." + Guid.NewGuid().ToString("N")[..12];
        var password = "Unlock#Pass2026";
        await service.CreateUserAsync(adminId, new CreateUserRequest(
            username, "مستخدم يُفتح قفله", password, ["viewer"]));

        var userId = await _database.DbContext.Users
            .Where(u => u.Username == username).Select(u => u.Id).SingleAsync();

        for (var i = 0; i < LocalIdentityProvider.MaxFailedAttempts; i++)
        {
            (await identity.AuthenticateAsync(username, "wrong")).Success.Should().BeFalse();
        }

        var lockedUser = await _database.DbContext.Users.FirstAsync(u => u.Id == userId);
        lockedUser.LockedUntil.Should().NotBeNull();
        lockedUser.FailedAttempts.Should().Be(LocalIdentityProvider.MaxFailedAttempts);

        var unlocked = await service.UnlockAsync(adminId, userId, "فتح قفل الاختبار");
        unlocked.IsLockedNow.Should().BeFalse();
        unlocked.FailedAttempts.Should().Be(0);

        (await identity.AuthenticateAsync(username, password)).Success.Should().BeTrue(
            "بعد فتح القفل تعود محاولات الدخول الصحيحة للنجاح");

        var unlockAudit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "user.unlocked" && a.EntityId == userId.ToString())
            .OrderByDescending(a => a.At)
            .FirstAsync();
        unlockAudit.Reason.Should().Contain("فتح قفل الاختبار");
    }

    /// <summary>حساب بلا أدوار (أو بدور محدد) يُنشأ مباشرةً لاختبارات الرفض.</summary>
    private async Task<Guid> CreateBareUserAsync(string? roleCode = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات",
            PasswordHash = PasswordHasher.Hash("Bare#User2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);

        if (roleCode is not null)
        {
            var roleId = await _database.DbContext.Roles
                .Where(r => r.Code == roleCode).Select(r => r.Id).FirstAsync();
            _database.DbContext.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = roleId,
                AssignedAt = DateTimeOffset.UtcNow,
            });
        }

        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }
}
