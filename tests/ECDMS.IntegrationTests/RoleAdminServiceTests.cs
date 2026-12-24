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
/// تحرير مصفوفة الأدوار × الصلاحيات على PostgreSQL حقيقي (وثيقة 08 أقسام د، هـ):
/// فرض role.manage على القراءة والكتابة مع تدوين الرفض، قراءة الكتالوج والمنح من القاعدة،
/// تفعيل المنح فوراً لمستخدم حقيقي مع قيد قبل/بعد وعدم تدوين الحفظ المطابق،
/// وحمايتا الخدمة (الإدارية خارج الاستثناء، وسحب role.manage عن الجميع) ورفض المجهول.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class RoleAdminServiceTests
{
    private readonly EcdmsTestDatabase _database;

    public RoleAdminServiceTests(EcdmsTestDatabase database) => _database = database;

    private RoleAdminService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    private async Task<List<string>> CurrentCodesAsync(string roleCode)
    {
        var roleId = await _database.DbContext.Roles
            .Where(r => r.Code == roleCode)
            .Select(r => r.Id)
            .SingleAsync();

        return await (
            from rp in _database.DbContext.RolePermissions
            where rp.RoleId == roleId
            select rp.Permission.Code)
            .OrderBy(code => code)
            .ToListAsync();
    }

    [DatabaseFact]
    public async Task Matrix_read_requires_role_manage_and_denies_are_audited()
    {
        var service = CreateService();
        var bareUserId = await CreateBareUserAsync();

        var act = async () => await service.GetMatrixAsync(bareUserId);

        var thrown = await act.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("role.manage");

        var denials = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied"
                && a.UserId == bareUserId
                && a.EntityId == "role.manage");
        denials.Should().Be(1, "رفض قراءة المصفوفة يُدوَّن باسم المنفّذ والصلاحية");
    }

    [DatabaseFact]
    public async Task Matrix_returns_catalog_with_arabic_modules_and_all_role_grants()
    {
        var matrix = await CreateService().GetMatrixAsync(await AdminIdAsync());

        matrix.Permissions.Should().HaveCount(55, "الكتالوج 55 صلاحية حسب وثيقة 08 قسم ب");
        matrix.Permissions.Single(p => p.Code == "report.create").Module.Should().Be("البلاغات");
        matrix.Permissions.Single(p => p.Code == "user.manage").Module.Should().Be("الإدارة");
        matrix.Permissions.Should().OnlyContain(p => !string.IsNullOrWhiteSpace(p.NameAr));

        matrix.Roles.Should().HaveCount(10, "الأدوار العشرة الأولية ولا يُحذف منها");
        matrix.Roles.Single(r => r.Code == "sys_admin").IsSystem.Should().BeTrue();
        matrix.Roles.Sum(r => r.PermissionCodes.Count).Should().Be(282, "282 منحاً حسب سجل المرحلة");

        var viewer = matrix.Roles.Single(r => r.Code == "viewer");
        viewer.PermissionCodes.Should().Contain("map.view");
        viewer.PermissionCodes.Should().Contain("report_gen.view");
        viewer.PermissionCodes.Should().NotContain("audit.view", "العرض قراءة فقط حسب المصفوفة");
    }

    [DatabaseFact]
    public async Task Grant_takes_effect_immediately_and_records_before_after_without_duplicates()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        // مستخدم حقيقي بدور auditor — المنح يظهر في صلاحياته فور الحفظ.
        var userId = await CreateBareUserAsync(roleCode: "auditor");
        var permissions = new PermissionService(
            _database.DbContext, new AuditWriter(_database.DbContext));

        (await permissions.GetPermissionsAsync(userId)).Should().NotContain("report.create");

        var auditorCodes = await CurrentCodesAsync("auditor");
        auditorCodes.Should().NotContain("report.create");

        var updated = await service.SetRolePermissionsAsync(
            adminId,
            "auditor",
            [.. auditorCodes, "report.create"],
            "تغطية مراجعة إضافية");

        updated.PermissionCodes.Should().Contain("report.create");
        (await permissions.GetPermissionsAsync(userId)).Should().Contain("report.create",
            "منح الصلاحية يظهر فوراً في مسار فرض الصلاحيات للمستخدم الحامل للدور");

        var auditorRoleId = await _database.DbContext.Roles
            .Where(r => r.Code == "auditor")
            .Select(r => r.Id)
            .SingleAsync();

        var log = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "role.permissions_changed"
                && a.EntityId == auditorRoleId.ToString())
            .OrderByDescending(a => a.At)
            .FirstAsync();
        log.Reason.Should().Be("تغطية مراجعة إضافية");
        log.UserId.Should().Be(adminId, "القيد باسم المنفّذ");
        log.Before.Should().NotContain("report.create", "لقطة قبل لا تعرف الصلاحية الجديدة");
        log.After.Should().Contain("report.create");

        // الحفظ المطابق لا يُنتج قيداً جديداً (تغيير بلا فرق = بلا قيد).
        await service.SetRolePermissionsAsync(
            adminId, "auditor", updated.PermissionCodes, "إعادة الحفظ بلا تغيير");

        var auditCount = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "role.permissions_changed"
                && a.EntityId == auditorRoleId.ToString());
        auditCount.Should().Be(1, "الحفظ المطابق بلا قيد تدقيق جديد");

        // إعادة الحالة الأصلية لأن القاعدة مشتركة بين صفوف المجموعة.
        await service.SetRolePermissionsAsync(adminId, "auditor", auditorCodes, "تنظيف الاختبار");
    }

    [DatabaseFact]
    public async Task Administrative_permissions_are_rejected_outside_exception_roles()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        var viewerCodes = await CurrentCodesAsync("viewer");

        var viewerGrant = async () => await service.SetRolePermissionsAsync(
            adminId, "viewer", [.. viewerCodes, "user.manage"], "منح إداري لدور العرض");

        (await viewerGrant.Should().ThrowAsync<DomainException>())
            .WithMessage("*الصلاحيات الإدارية*");

        // auditor خارج الاستثناء أيضاً — ومنح role.manage له يُرفض بالسبب نفسه.
        var auditorCodes = await CurrentCodesAsync("auditor");
        var auditorGrant = async () => await service.SetRolePermissionsAsync(
            adminId, "auditor", [.. auditorCodes, "role.manage"], "محاولة توسيع الإدارة");

        (await auditorGrant.Should().ThrowAsync<DomainException>())
            .WithMessage("*الصلاحيات الإدارية*");

        // والرفض لا يترك أثراً: المنح كما كانت.
        (await CurrentCodesAsync("viewer")).Should().BeEquivalentTo(viewerCodes);
    }

    [DatabaseFact]
    public async Task Role_manage_cannot_be_revoked_from_all_roles_at_once()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        var sysAdminCodes = await CurrentCodesAsync("sys_admin");
        sysAdminCodes.Should().Contain("role.manage", "البذرة تمنح sys_admin كل الصلاحيات");

        // 1) سحبها عن sys_admin حين لا حامل آخر = مرفوض.
        var lastHolder = async () => await service.SetRolePermissionsAsync(
            adminId,
            "sys_admin",
            sysAdminCodes.Where(c => c != "role.manage").ToArray(),
            "محاولة سحب الإدارة كاملة");

        (await lastHolder.Should().ThrowAsync<DomainException>())
            .WithMessage("*role.manage*");

        // 2) مع بقاء مسار ثانٍ مفتوحاً (ops_manager يستلمها) يصبح السحب ممكناً —
        //    لكن المنفّذ شخصياً يخسر الصلاحية مع دوره، فالإعادة بمسؤول مؤقت يملك المسار البديل.
        var opsCodes = await CurrentCodesAsync("ops_manager");
        await service.SetRolePermissionsAsync(
            adminId, "ops_manager", [.. opsCodes, "role.manage"], "تجهيز مسار بديل");

        var backupUserId = await CreateBareUserAsync(roleCode: "ops_manager");

        var withdrawn = await service.SetRolePermissionsAsync(
            adminId,
            "sys_admin",
            sysAdminCodes.Where(c => c != "role.manage").ToArray(),
            "نقل الإدارة مؤقتاً");

        withdrawn.PermissionCodes.Should().NotContain("role.manage");
        (await CurrentCodesAsync("ops_manager")).Should().Contain("role.manage");

        // 3) الإعادة بمسؤول يملك المسار البديل، ثم تنظيف ops_manager بالمنفّذ الأصلي المستعاد.
        await service.SetRolePermissionsAsync(
            backupUserId, "sys_admin", sysAdminCodes, "إعادة الإدارة الأصلية");
        await service.SetRolePermissionsAsync(
            adminId, "ops_manager", opsCodes, "تنظيف الاختبار");

        // حذف المستخدم المؤقت — القاعدة مشتركة بين صفوف المجموعة.
        var backupUser = await _database.DbContext.Users
            .Include(u => u.UserRoles)
            .SingleAsync(u => u.Id == backupUserId);
        _database.DbContext.UserRoles.RemoveRange(backupUser.UserRoles);
        _database.DbContext.Users.Remove(backupUser);
        await _database.DbContext.SaveChangesAsync();

        (await CurrentCodesAsync("sys_admin")).Should().BeEquivalentTo(sysAdminCodes);
        (await CurrentCodesAsync("ops_manager")).Should().BeEquivalentTo(opsCodes);
    }

    [DatabaseFact]
    public async Task Unknown_role_or_permission_is_rejected()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        var unknownRole = async () => await service.SetRolePermissionsAsync(
            adminId, "no_such_role", ["report.create"], null);

        (await unknownRole.Should().ThrowAsync<DomainException>())
            .WithMessage("*دور غير معروف*");

        var unknownPermission = async () => await service.SetRolePermissionsAsync(
            adminId, "viewer", ["no.such.permission"], null);

        (await unknownPermission.Should().ThrowAsync<DomainException>())
            .WithMessage("*غير معروفة*");
    }

    /// <summary>حساب بلا أدوار (أو بدور محدد) يُنشأ مباشرةً لاختبارات الفرض والتفعيل.</summary>
    private async Task<Guid> CreateBareUserAsync(string? roleCode = null)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم اختبار المصفوفة",
            PasswordHash = PasswordHasher.Hash("Matrix#User2026"),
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
