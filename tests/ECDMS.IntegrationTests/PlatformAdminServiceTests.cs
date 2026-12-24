using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Administration;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// خدما المنصة الإداريتان على PostgreSQL الحقيقي: الإعدادات تُقرأ وتُحرَّر خلف
/// <c>settings.manage</c> بقيد تدقيق قبل/بعد وتحقق نوع JSON (رقم لا يصبح نصاً)،
/// واستعلام التدقيق قراءة فقط خلف <c>audit.view</c> بفلاتر تركّبها الخدمة —
/// والرفض للغير مخول يُدوَّن في التدقيق نفسه.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class PlatformAdminServiceTests
{
    private readonly EcdmsTestDatabase _database;

    public PlatformAdminServiceTests(EcdmsTestDatabase database) => _database = database;

    private SettingsService CreateSettingsService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private AuditQueryService CreateAuditQueryService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    private async Task<Guid> CreateBareUserAsync()
    {
        var user = new ECDMS.Infrastructure.Data.Entities.User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات إدارية",
            PasswordHash = PasswordHasher.Hash("Bare#Platform2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);
        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }

    [DatabaseFact]
    public async Task Settings_update_is_audited_with_before_after_and_type_checked()
    {
        var service = CreateSettingsService();
        var adminId = await AdminIdAsync();

        // الإعدادات المزروعة قابلة للقراءة للمسؤول.
        var listed = await service.ListAsync(adminId);
        listed.Should().Contain(s => s.Key == "alerts.overdue_hours");

        // تعديل رقمي: القيمة تُحفظ والتعديل يُدوَّن قبل/بعد.
        var updated = await service.UpdateAsync(adminId, "alerts.overdue_hours", "48");
        updated.ValueJson.Should().Be("48");

        var audit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "settings.updated" && a.UserId == adminId)
            .OrderByDescending(a => a.At)
            .FirstAsync();
        var after = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(audit.After!);
        after.GetProperty("Key").GetString().Should().Be("alerts.overdue_hours");

        // النوع يجب أن يطابق الأصل: رقم لا يُقبل كنص.
        var wrongType = async () => await service.UpdateAsync(adminId, "alerts.overdue_hours", "\"48\"");
        (await wrongType.Should().ThrowAsync<DomainException>())
            .WithMessage("*رقم*", "الرقم لا يتحول نصاً — الخدمات تقرأ القيم بنوعها");

        // مفتاح غير معروف = رفض (لا مفاتيح مفتوحة).
        var unknown = async () => await service.UpdateAsync(adminId, "مفتاح.لا.يوجد", "1");
        (await unknown.Should().ThrowAsync<DomainException>())
            .WithMessage("*غير معروف*");

        // إعادة القيمة الأصلية لعدم التأثير على بقية الاختبارات.
        await service.UpdateAsync(adminId, "alerts.overdue_hours", "24");
    }

    [DatabaseFact]
    public async Task Settings_require_permission_and_denial_is_audited()
    {
        var service = CreateSettingsService();
        var bareUserId = await CreateBareUserAsync();

        var forbiddenList = async () => await service.ListAsync(bareUserId);
        (await forbiddenList.Should().ThrowAsync<ForbiddenException>())
            .WithMessage("*settings.manage*");

        var forbiddenUpdate = async () => await service.UpdateAsync(bareUserId, "alerts.overdue_hours", "12");
        (await forbiddenUpdate.Should().ThrowAsync<ForbiddenException>())
            .WithMessage("*settings.manage*");

        var denials = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied" && a.UserId == bareUserId);
        denials.Should().BeGreaterThan(1, "كل محاولة رفض مدوَّنة في التدقيق");
    }

    [DatabaseFact]
    public async Task Audit_query_filters_compose_and_require_permission()
    {
        var query = CreateAuditQueryService();
        var adminId = await AdminIdAsync();

        // السجل يحمل أفعالاً متنوعة من الاختبارات السابقة (بذر + صلاحيات + إعدادات).
        var all = await query.QueryAsync(adminId, new AuditLogFilter(Limit: 20));
        all.Should().NotBeEmpty("البذر والاختبارات سجّلت أفعالاً في audit_logs");

        // فلتر الفعل: النتيجة كلها تحوي النص المطلوب.
        var filtered = await query.QueryAsync(adminId, new AuditLogFilter(ActionContains: "permission", Limit: 20));
        filtered.Should().NotBeEmpty("محاولات الرفض السابقة موجودة في السجل");
        filtered.Should().OnlyContain(a => a.Action.Contains("permission"));

        // فلتر المستخدم: النتيجة كلها له.
        var admin = await _database.DbContext.Users.Where(u => u.Id == adminId).Select(u => u.Username).SingleAsync();
        var byUser = await query.QueryAsync(adminId, new AuditLogFilter(UsernameContains: admin, Limit: 20));
        byUser.Should().OnlyContain(a => a.Username == admin);

        // حد الصفحة مقيّد: 500 كحد أقصى مهما طُلب.
        var clamped = await query.QueryAsync(adminId, new AuditLogFilter(Limit: 100000));
        clamped.Count.Should().BeLessThanOrEqualTo(500, "لا سحب الجدول كاملاً إلى الواجهة");

        // غير مخول = ForbiddenException مدوَّن.
        var bareUserId = await CreateBareUserAsync();
        var forbidden = async () => await query.QueryAsync(bareUserId, new AuditLogFilter());
        (await forbidden.Should().ThrowAsync<ForbiddenException>())
            .WithMessage("*audit.view*");
    }
}
