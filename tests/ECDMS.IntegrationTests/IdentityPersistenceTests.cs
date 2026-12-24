using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Data.Seed;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// اختبارات تكامل حقيقية على PostgreSQL: الترحيلات، البذر، المصادقة، فرض الصلاحيات، والتدقيق.
/// كل اختبار ينشئ مستخدميه بنفسه (أسماء فريدة) حتى لا يعتمد ترتيب التنفيذ على حالة سابقة.
/// عند غياب <see cref="EcdmsTestDatabase.ConnectionStringVariable"/> تُعلن الاختبارات تخطياً صريحاً.
/// ضمن مجموعة <see cref="EcdmsDatabaseTestsGroup.Name"/>: Fixture واحد تشترك فيه كل صفوف قاعدة البيانات.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class IdentityPersistenceTests
{
    private const string MigrationName = "InitialIdentityAndAudit";

    private readonly EcdmsTestDatabase _database;

    public IdentityPersistenceTests(EcdmsTestDatabase database) => _database = database;

    [DatabaseFact]
    public async Task Migrations_are_applied_and_none_pending()
    {

        var applied = await _database.DbContext.Database.GetAppliedMigrationsAsync();
        var pending = await _database.DbContext.Database.GetPendingMigrationsAsync();

        applied.Should().Contain(name => name.EndsWith(MigrationName, StringComparison.Ordinal),
            "الترحيل الأولي هو مسار إنشاء المخطط في الإنتاج");
        pending.Should().BeEmpty("قاعدة الاختبار تُبنى بالترحيلات كاملة قبل التشغيل");
    }

    [DatabaseFact]
    public async Task First_seed_populates_catalog_matrix_and_reference_data()
    {

        _database.SeedResult.PermissionsAdded.Should().Be(55, "كتالوج الصلاحيات المعتمد 55 صلاحية");
        _database.SeedResult.RolesAdded.Should().Be(10, "الأدوار المعتمدة عشرة");
        _database.SeedResult.MatrixApplied.Should().BeTrue();
        _database.SeedResult.ReferenceDataApplied.Should().BeTrue();
        _database.SeedResult.BootstrapAdminCreated.Should().BeTrue();

        var permissions = await _database.DbContext.Permissions.CountAsync();
        var roles = await _database.DbContext.Roles.CountAsync();
        var grants = await _database.DbContext.RolePermissions.CountAsync();
        var referenceRows = await _database.DbContext.ReferenceData.CountAsync();

        permissions.Should().Be(55);
        roles.Should().Be(10);
        grants.Should().BeGreaterThanOrEqualTo(permissions,
            "لا صلاحية معتمدة تُترك بلا دور يملكها");
        referenceRows.Should().Be(21);
    }

    [DatabaseFact]
    public async Task Second_seed_is_noop_and_never_duplicates_bootstrap_admin()
    {

        var before = await CountAllAsync(_database.DbContext);

        var second = await DbSeeder.ApplyAsync(
            _database.DbContext, "it.seed.probe", "It#SeedProbe!2026");

        second.PermissionsAdded.Should().Be(0);
        second.RolesAdded.Should().Be(0);
        second.MatrixApplied.Should().BeFalse("المصفوفة تُزرع مرة واحدة حتى لا تُمحى تعديلات المشغّل");
        second.ReferenceDataApplied.Should().BeFalse();
        second.BootstrapAdminCreated.Should().BeFalse();

        (await CountAllAsync(_database.DbContext)).Should().BeEquivalentTo(before);
    }

    [DatabaseFact]
    public async Task Login_succeeds_and_returns_role_and_permission_claims()
    {

        var (username, password) = await CreateUserAsync("sys_admin");

        var identity = new LocalIdentityProvider(_database.DbContext, new AuditWriter(_database.DbContext));
        var result = await identity.AuthenticateAsync(username, password);

        result.Success.Should().BeTrue();
        result.Reason.Should().Be(AuthFailureReason.None);
        result.User.Should().NotBeNull();
        result.User!.Username.Should().Be(username);
        result.User.Roles.Should().Contain("sys_admin");
        result.User.Permissions.Should().Contain("incident.create",
            "صلاحيات المستخدم تُبنى من مصفوفة الأدوار في قاعدة البيانات");
        result.User.SessionToken.Should().NotBeNullOrWhiteSpace();
    }

    [DatabaseFact]
    public async Task Wrong_password_fails_with_arabic_message_and_is_audited()
    {

        var (username, _) = await CreateUserAsync("viewer");
        var user = await _database.DbContext.Users.FirstAsync(u => u.Username == username);

        var identity = new LocalIdentityProvider(_database.DbContext, new AuditWriter(_database.DbContext));
        var result = await identity.AuthenticateAsync(username, "not-the-password");

        result.Success.Should().BeFalse();
        result.Reason.Should().Be(AuthFailureReason.InvalidCredentials);
        result.Message.Should().Contain("غير صحيحة").And.NotContain("Exception");

        var audited = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "user.login_failed" && a.EntityId == user.Id.ToString())
            .CountAsync();
        audited.Should().Be(1);

        (await _database.DbContext.Users.FirstAsync(u => u.Id == user.Id))
            .FailedAttempts.Should().Be(1, "المحاولة الفاشلة تُعدّ على المستخدم نفسه");
    }

    [DatabaseFact]
    public async Task Account_locks_after_five_failed_attempts()
    {

        var (username, password) = await CreateUserAsync("viewer");
        var identity = new LocalIdentityProvider(_database.DbContext, new AuditWriter(_database.DbContext));

        for (var attempt = 0; attempt < LocalIdentityProvider.MaxFailedAttempts; attempt++)
        {
            (await identity.AuthenticateAsync(username, "wrong")).Success.Should().BeFalse();
        }

        var locked = await identity.AuthenticateAsync(username, password);

        locked.Success.Should().BeFalse();
        locked.Reason.Should().Be(AuthFailureReason.AccountLocked);
        locked.Message.Should().Contain("مقفل");

        var user = await _database.DbContext.Users.FirstAsync(u => u.Username == username);
        user.LockedUntil.Should().NotBeNull();
        user.LockedUntil!.Value.Should().BeAfter(DateTimeOffset.UtcNow);
    }

    [DatabaseFact]
    public async Task Permission_service_allows_matrix_grant_and_denies_and_audits_others()
    {

        var (adminUsername, _) = await CreateUserAsync("sys_admin");
        var (bareUsername, _) = await CreateUserAsync(roleCode: null);

        var admin = await _database.DbContext.Users.FirstAsync(u => u.Username == adminUsername);
        var bare = await _database.DbContext.Users.FirstAsync(u => u.Username == bareUsername);

        var permissions = new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext));

        (await permissions.HasAsync(admin.Id, "incident.create")).Should().BeTrue();
        (await permissions.HasAsync(bare.Id, "incident.create")).Should().BeFalse();

        var act = async () => await permissions.EnsureAsync(bare.Id, "incident.create");

        var thrown = await act.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("incident.create");

        var denials = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied" && a.UserId == bare.Id);
        denials.Should().Be(1, "كل رفض صلاحية يُدوَّن باسم المستخدم والصلاحية المطلوبة");
    }    [DatabaseFact]
    public async Task Audit_log_is_append_only()
    {
        // سياق منفصل بقصد: المخالفة تُبقي القيد في حالة مرفوضة داخل المتعقّب،
        // فلا يجوز إفساد سياق الاختبارات المشترك بها (السلوك مُوثَّق في EcdmsDbContext).
        await using var context = new EcdmsDbContext(EcdmsDatabase.CreateOptions(_database.ConnectionString));

        var audit = new AuditLog
        {
            Id = Guid.NewGuid(),
            At = DateTimeOffset.UtcNow,
            Action = "it.append_only_probe",
            EntityType = "Test",
            EntityId = Guid.NewGuid().ToString(),
        };

        context.AuditLogs.Add(audit);
        await context.SaveChangesAsync();

        audit.Action = "it.append_only_probe_modified";
        var update = async () => await context.SaveChangesAsync();
        await update.Should().ThrowAsync<DomainException>();

        // السلوك المتوقع والمقصود: أي حفظ لاحق على السياق نفسه يُرفض حتى يُتخلّص منه
        // أو يُفرَّغ متعقّبه — فشل صاخب لا صامت.
        var afterViolation = async () => await context.SaveChangesAsync();
        await afterViolation.Should().ThrowAsync<DomainException>();

        context.ChangeTracker.Clear();

        await using (var verifier = new EcdmsDbContext(EcdmsDatabase.CreateOptions(_database.ConnectionString)))
        {
            var reloaded = await verifier.AuditLogs.FirstAsync(a => a.Id == audit.Id);
            reloaded.Action.Should().Be("it.append_only_probe", "المحاولة المرفوضة لم تصل إلى قاعدة البيانات");

            verifier.AuditLogs.Remove(reloaded);
            var delete = async () => await verifier.SaveChangesAsync();
            await delete.Should().ThrowAsync<DomainException>();
            verifier.ChangeTracker.Clear();
        }
    }

    [DatabaseFact]
    public async Task Audit_payloads_never_contain_password_material()
    {

        const string secret = "Audit#Probe!2026";
        var (username, _) = await CreateUserAsync("viewer", password: secret);

        var identity = new LocalIdentityProvider(_database.DbContext, new AuditWriter(_database.DbContext));
        await identity.AuthenticateAsync(username, secret);
        await identity.AuthenticateAsync(username, "wrong-" + secret);

        // before/after عمودا jsonb — نجلب ثم نفحص في الذاكرة.
        var payloads = await _database.DbContext.AuditLogs
            .Select(a => new { a.Before, a.After, a.Reason })
            .ToListAsync();

        payloads.Should().NotBeEmpty();
        payloads.Should().OnlyContain(p =>
            (p.Before ?? string.Empty).Contains(secret, StringComparison.Ordinal) == false
            && (p.After ?? string.Empty).Contains(secret, StringComparison.Ordinal) == false
            && (p.Reason ?? string.Empty).Contains(secret, StringComparison.Ordinal) == false);
    }

    private async Task<(string Username, string Password)> CreateUserAsync(string? roleCode, string? password = null)
    {
        var username = "it." + Guid.NewGuid().ToString("N")[..12];
        var effectivePassword = password ?? "It#User!2026";

        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = username,
            FullName = "مستخدم اختبار تكامل",
            PasswordHash = PasswordHasher.Hash(effectivePassword),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        _database.DbContext.Users.Add(user);

        if (roleCode is not null)
        {
            var roleId = await _database.DbContext.Roles
                .Where(r => r.Code == roleCode)
                .Select(r => r.Id)
                .FirstAsync();

            _database.DbContext.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = roleId,
                AssignedAt = DateTimeOffset.UtcNow,
            });
        }

        await _database.DbContext.SaveChangesAsync();
        return (username, effectivePassword);
    }

    private static async Task<Dictionary<string, int>> CountAllAsync(EcdmsDbContext dbContext)
        => new()
        {
            ["permissions"] = await dbContext.Permissions.CountAsync(),
            ["roles"] = await dbContext.Roles.CountAsync(),
            ["grants"] = await dbContext.RolePermissions.CountAsync(),
            ["reference"] = await dbContext.ReferenceData.CountAsync(),
            ["users"] = await dbContext.Users.CountAsync(),
        };
}
