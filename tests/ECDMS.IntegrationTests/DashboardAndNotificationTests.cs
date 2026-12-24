using ECDMS.Application.Dashboard;
using ECDMS.Application.Identity;
using ECDMS.Application.Notifications;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Dashboard;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Notifications;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.IntegrationTests;

/// <summary>
/// T-24 (لوحة القيادة تعكس DB) وتنبيهات الإشعارات على PostgreSQL الحقيقي:
/// المؤشرات تُحسب باستعلامات مباشرة وقت الفتح — إضافة سجل تغيّر الرقم (لا رقم
/// ثابت)، وبلاطة بلا صلاحية تظهر غير متاحة بسببها لا برقم مُفترض؛ وتنبيهات
/// التأخر تولَّد مرة واحدة لكل مهمة مهما كرّر التوليد (idempotent) ومن عتبة
/// الإعداد لا من رقم في الكود.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class DashboardAndNotificationTests
{
    private readonly EcdmsTestDatabase _database;

    public DashboardAndNotificationTests(EcdmsTestDatabase database) => _database = database;

    private DashboardService CreateDashboardService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)));

    private NotificationService CreateNotificationService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    private async Task<Guid> CreateIncidentAsync(SeverityLevel severity = SeverityLevel.Medium)
    {
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"INC-2026-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
            Title = "حادثة اختبار لوحة القيادة",
            Description = "وصف مختبر",
            Severity = severity,
            Status = IncidentStatus.Confirmed,
            IncidentTypeId = await _database.DbContext.IncidentTypes.Select(t => t.Id).FirstAsync(),
            DiscoveredAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = await AdminIdAsync(),
        };
        _database.DbContext.Incidents.Add(incident);
        await _database.DbContext.SaveChangesAsync();
        return incident.Id;
    }

    [DatabaseFact]
    public async Task T24_indicators_reflect_database_changes_not_fixed_numbers()
    {
        var dashboard = CreateDashboardService();
        var adminId = await AdminIdAsync();

        // اللقطة الأولى: عدد الحوادث النشطة يساوي الاستعلام الفعلي في القاعدة.
        var before = await dashboard.GetSnapshotAsync(adminId);
        var dbCount = await _database.DbContext.Incidents
            .CountAsync(i => !i.IsArchived && i.Status != IncidentStatus.Closed);
        var activeTile = before.Indicators.Single(t => t.Key == "incidents_active");
        activeTile.IsAvailable.Should().BeTrue("المسؤول يملك incident.view");
        activeTile.Value.Should().Be(dbCount.ToString(),
            "المؤشر = استعلام مباشر على القاعدة وقت الفتح (T-24)");

        // إضافة حادثة حرجة: الرقمان يتحركان معاً — لا رقم ثابت (T-24: «رقم ثابت لا يتغير = فشل»).
        await CreateIncidentAsync(SeverityLevel.Critical);

        var after = await dashboard.GetSnapshotAsync(adminId);
        var activeAfter = after.Indicators.Single(t => t.Key == "incidents_active");
        var severeAfter = after.Indicators.Single(t => t.Key == "incidents_severe");

        int.Parse(activeAfter.Value).Should().Be(int.Parse(activeTile.Value) + 1,
            "الحادثة الجديدة تزيد المؤشر مباشرة");
        int.Parse(severeAfter.Value).Should().BeGreaterThan(0,
            "الحادثة الحرجة تظهر في مؤشر الخطورة");
        after.GeneratedAt.Should().BeAfter(before.GeneratedAt.AddSeconds(-1),
            "كل لقطة تُولَّد وقت طلبها");
    }

    [DatabaseFact]
    public async Task T24_tile_without_permission_shows_reason_not_a_number()
    {
        var dashboard = CreateDashboardService();

        // مستخدم بلا أي صلاحية: كل البلاطات غير متاحة بسببها لا بأرقام محسوبة.
        var bare = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات لوحة",
            PasswordHash = PasswordHasher.Hash("Bare#Dashboard2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(bare);
        await _database.DbContext.SaveChangesAsync();

        var snapshot = await dashboard.GetSnapshotAsync(bare.Id);

        snapshot.Indicators.Should().NotBeEmpty();
        snapshot.Indicators.Should().OnlyContain(t => !t.IsAvailable,
            "بلا صلاحية = بلا بلاطة متاحة — لا رقم وهمي");
        snapshot.Indicators.Should().OnlyContain(t => !string.IsNullOrWhiteSpace(t.Hint),
            "كل بلاطة غير متاحة تحمل سببها (كود الصلاحية الناقصة)");
        snapshot.CanViewReports.Should().BeFalse();
        snapshot.CanViewIncidents.Should().BeFalse();
    }

    [DatabaseFact]
    public async Task Overdue_alerts_are_generated_once_per_task_from_configured_threshold()
    {
        var notifications = CreateNotificationService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        // مهمة مستحقة متجاوزة (استحقاق قبل 48 ساعة) بحالة مفتوحة.
        var task = new WorkTask
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"TSK-2026-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
            IncidentId = incidentId,
            Title = "مهمة متأخرة عن موعدها",
            Status = TaskStatus.Assigned,
            Priority = TaskPriority.High,
            AssigneeId = adminId,
            DueAt = DateTimeOffset.UtcNow.AddHours(-48),
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = adminId,
        };
        _database.DbContext.Tasks.Add(task);
        await _database.DbContext.SaveChangesAsync();

        // التوليد الأول ينشئ تنبيهاً واحداً للمهمة.
        var first = await notifications.GenerateOverdueAlertsAsync(adminId);
        first.Should().BeGreaterThan(0, "المهمة المتأخرة تستحق تنبيهاً");

        // التوليد المكرر لا يضاعف التنبيه (idempotent) مهما كرّر.
        var second = await notifications.GenerateOverdueAlertsAsync(adminId);
        second.Should().Be(0, "تنبيه التأخر يُنشأ مرة واحدة لكل مهمة مهما كُرّر التوليد");

        var alerts = await _database.DbContext.Notifications
            .Where(n => n.Type == "task.overdue" && n.TaskId == task.Id)
            .ToListAsync();
        alerts.Should().HaveCount(1);
        alerts[0].Title.Should().Contain("تأخر", "التنبيه يحمل وصفاً عربياً واضحاً");
    }

    [DatabaseFact]
    public async Task Inbox_is_scoped_to_its_user_and_mark_read_does_not_touch_others()
    {
        var notifications = CreateNotificationService();
        var adminId = await AdminIdAsync();

        // إشعاران لحسابين مختلفين.
        var adminNotification = new Notification
        {
            Id = Guid.NewGuid(),
            UserId = adminId,
            Type = "manual.test",
            Title = "إشعار المسؤول",
            Body = "محتوى إشعار المسؤول",
            IsRead = false,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var other = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "صاحب صندوق آخر",
            PasswordHash = PasswordHasher.Hash("Bare#Inbox2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        var otherNotification = new Notification
        {
            Id = Guid.NewGuid(),
            UserId = other.Id,
            Type = "manual.test",
            Title = "إشعار الآخر",
            IsRead = false,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(other);
        _database.DbContext.Notifications.Add(adminNotification);
        _database.DbContext.Notifications.Add(otherNotification);
        await _database.DbContext.SaveChangesAsync();

        // صندوق كل مستخدم يحوي إشعاره فقط.
        var adminInbox = await notifications.GetInboxAsync(adminId);
        adminInbox.Should().Contain(n => n.Id == adminNotification.Id);
        adminInbox.Should().NotContain(n => n.Id == otherNotification.Id, "الصندوق مقتصراً على صاحبه");

        // عدّاد غير المقروء يخص المستخدم.
        var unread = await notifications.GetUnreadCountAsync(adminId, adminId);
        unread.Should().BeGreaterThan(0);

        // تعليم مقروءاً لا يمسّ إشعار الغير.
        await notifications.MarkReadAsync(adminId, adminNotification.Id);

        var otherStillUnread = await _database.DbContext.Notifications
            .AsNoTracking()
            .SingleAsync(n => n.Id == otherNotification.Id);
        otherStillUnread.IsRead.Should().BeFalse("تعليم إشعار لا يخرج عن صندوق صاحبه");

        // محاولة تعليم إشعار خارج الصندوق = رفض.
        var foreign = async () => await notifications.MarkReadAsync(adminId, otherNotification.Id);
        (await foreign.Should().ThrowAsync<Domain.Common.DomainException>())
            .WithMessage("*صندوقك*", "إشعار خارج صندوق المستخدم مرفوض برسالة واضحة");
    }
}
