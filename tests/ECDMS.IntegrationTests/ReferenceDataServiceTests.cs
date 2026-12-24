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
/// القوائم المرجعية على PostgreSQL الحقيقي: إضافة/تعديل بترخيص refdata.manage،
/// تفرّد الكود داخل النوع، وحذف جسدي مقتصراً على sys_admin بسجل تدقيق (وثيقة 07 أ5).
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class ReferenceDataServiceTests
{
    private readonly EcdmsTestDatabase _database;

    public ReferenceDataServiceTests(EcdmsTestDatabase database) => _database = database;

    private ReferenceDataService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    [DatabaseFact]
    public async Task Add_update_and_filter_items_by_type()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var typeA = "it_channel_" + Guid.NewGuid().ToString("N")[..8];
        var typeB = "it_source_" + Guid.NewGuid().ToString("N")[..8];

        try
        {
            var added = await service.AddItemAsync(
                adminId, new AddReferenceItemRequest(typeA, "it_sms", "قناة الاختبار", "Test Channel", 5));

        added.IsActive.Should().BeTrue("البند الجديد مفعّل افتراضياً");
        added.Rtype.Should().Be(typeA);

        var types = await service.GetTypesAsync(adminId);
        types.Should().Contain(typeA);

        var inTypeA = await service.GetItemsAsync(adminId, typeA);
        inTypeA.Should().ContainSingle(i => i.Code == "it_sms" && i.NameAr == "قناة الاختبار");

        // تفرّد الكود داخل النوع فقط: نفس الكود في نوع آخر مسموح.
        await service.AddItemAsync(
            adminId, new AddReferenceItemRequest(typeB, "it_sms", "مصدر الاختبار", null, 1));

        var duplicate = async () => await service.AddItemAsync(
            adminId, new AddReferenceItemRequest(typeA, "it_sms", "مكرر", null, 2));
        (await duplicate.Should().ThrowAsync<DomainException>()).WithMessage("*بند برمز فريد*");

        // التعديل ينعكس ويُدوَّن قبل/بعد.
        var updated = await service.UpdateItemAsync(
            adminId, added.Id, "قناة الاختبار (مُحدَّثة)", "Test Channel Updated", 9, isActive: false);

        updated.NameAr.Should().Be("قناة الاختبار (مُحدَّثة)");
        updated.Sort.Should().Be(9);
        updated.IsActive.Should().BeFalse();

        // التدقيق يُخزَّن jsonb؛ المقارنة عبر تحليل JSON لا عبر نص مفرّط (العربية تُهرَّب تلقائياً).
        var audit = await _database.DbContext.AuditLogs
            .FirstAsync(a => a.Action == "refdata.updated" && a.EntityId == added.Id.ToString());
        audit.UserId.Should().Be(adminId);

        using var before = System.Text.Json.JsonDocument.Parse(audit.Before!);
        before.RootElement.GetProperty("NameAr").GetString().Should().Be("قناة الاختبار");
        before.RootElement.GetProperty("IsActive").GetBoolean().Should().BeTrue("قبل التعديل كان مفعّلاً");
        before.RootElement.GetProperty("Sort").GetInt32().Should().Be(5);

        using var after = System.Text.Json.JsonDocument.Parse(audit.After!);
        after.RootElement.GetProperty("NameAr").GetString().Should().Be("قناة الاختبار (مُحدَّثة)");
        after.RootElement.GetProperty("IsActive").GetBoolean().Should().BeFalse("التعطيل موثَّق بقبل/بعد");
        after.RootElement.GetProperty("Sort").GetInt32().Should().Be(9);

        // التصفية بالنوع: بنود النوع B لا تظهر ضمن النوع A.
        (await service.GetItemsAsync(adminId, typeA))
            .Should().NotContain(i => i.Rtype == typeB);
        }
        finally
        {
            // تنظيف بمقتضى الاختبار: بنود الاختبار تخرج من القاعدة حتى تبقى عدّادات البذر دقيقةً
            // (اختبارات أخرى تتحقق من 21 بنداً مزروعاً).
            var leftovers = await _database.DbContext.ReferenceData
                .Where(r => r.Rtype == typeA || r.Rtype == typeB)
                .ToListAsync();
            _database.DbContext.ReferenceData.RemoveRange(leftovers);
            await _database.DbContext.SaveChangesAsync();
        }
    }

    [DatabaseFact]
    public async Task Reads_require_refdata_manage_and_denials_are_audited()
    {
        var service = CreateService();
        var bareId = await CreateBareUserAsync();

        var types = async () => await service.GetTypesAsync(bareId);
        var thrown = await types.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("refdata.manage");

        var denial = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "permission.denied"
                && a.UserId == bareId
                && a.EntityId == "refdata.manage")
            .CountAsync();
        denial.Should().Be(1);
    }

    [DatabaseFact]
    public async Task Physical_delete_is_sys_admin_only_and_audited_both_ways()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        // محرّر بصلاحية refdata.manage فقط عبر دور مدير العمليات (المصفوفة: Sa+Om):
        // يقرأ ويضيف، لكنه لا يحذف جسدياً (بند أ5 من وثيقة 07) — الأدوار قابلة للتهيئة (D-01).
        var editorId = await CreateRefDataManagerAsync();
        var type = "it_del_" + Guid.NewGuid().ToString("N")[..8];
        var item = await service.AddItemAsync(
            editorId, new AddReferenceItemRequest(type, "it_probe", "بند الاختبار", null, 1));

        var denied = async () => await service.DeleteItemAsync(editorId, item.Id);
        (await denied.Should().ThrowAsync<DomainException>()).WithMessage("*sys_admin*");

        (await _database.DbContext.ReferenceData.AnyAsync(r => r.Id == item.Id))
            .Should().BeTrue("البند باقٍ بعد الرفض");
        (await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "refdata.delete_denied" && a.EntityId == item.Id.ToString()))
            .Should().Be(1, "الرفض يُدوَّن باسم محاولته");

        // مسؤول النظام يحذف، والقيد يحمل لقطة ما حُذف.
        await service.DeleteItemAsync(adminId, item.Id);

        (await _database.DbContext.ReferenceData.AnyAsync(r => r.Id == item.Id))
            .Should().BeFalse("حذف جسدي ناجح لمسؤول النظام");

        var deletedAudit = await _database.DbContext.AuditLogs
            .FirstAsync(a => a.Action == "refdata.deleted" && a.EntityId == item.Id.ToString());
        deletedAudit.UserId.Should().Be(adminId);
        deletedAudit.Before.Should().Contain("it_probe").And.Contain(type);
        deletedAudit.After.Should().BeNull();
    }

    [DatabaseFact]
    public async Task Adding_item_requires_permission()
    {
        var service = CreateService();
        var bareId = await CreateBareUserAsync();

        var add = async () => await service.AddItemAsync(
            bareId, new AddReferenceItemRequest("it_x", "it_y", "بند", null, 0));

        (await add.Should().ThrowAsync<ForbiddenException>()).Which.PermissionCode
            .Should().Be("refdata.manage");
    }

    /// <summary>حساب بلا أدوار لاختبارات الرفض.</summary>
    private async Task<Guid> CreateBareUserAsync()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات",
            PasswordHash = ECDMS.Infrastructure.Auth.PasswordHasher.Hash("Bare#User2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);
        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>حساب بدور مدير العمليات: يملك refdata.manage ولا يكون sys_admin (حدود من الأدبار لا من الكود).</summary>
    private async Task<Guid> CreateRefDataManagerAsync()
    {
        var dbContext = _database.DbContext;

        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "محرر قوائم الاختبار",
            PasswordHash = PasswordHasher.Hash("Editor#User2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        dbContext.Users.Add(user);

        var roleId = await dbContext.Roles
            .Where(r => r.Code == "ops_manager").Select(r => r.Id).SingleAsync();
        dbContext.UserRoles.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = roleId,
            AssignedAt = DateTimeOffset.UtcNow,
        });

        await dbContext.SaveChangesAsync();
        return user.Id;
    }
}
