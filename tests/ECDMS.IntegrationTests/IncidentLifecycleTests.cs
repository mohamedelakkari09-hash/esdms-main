using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Incidents;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// دورة حياة الحادث على PostgreSQL حقيقي — T-21 (انتقال غير مسموح يُرفض والصحيح يمشي)،
/// T-05 (تغيير خطورة بسبب إلزامي مدوَّن)، وقواعد R-02 (سبب إغلاق ≥ 10 أحرف) وR-03 (إعادة
/// فتح بسبب) وR-06 (الإغلاق الاستثنائي خلف close_override ويظهر في التدقيق) — كل انتقال
/// يكتب سطراً جديداً في سجل يُضاف فقط.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class IncidentLifecycleTests
{
    private readonly EcdmsTestDatabase _database;

    public IncidentLifecycleTests(EcdmsTestDatabase database) => _database = database;

    private IncidentService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    [DatabaseFact]
    public async Task T21_invalid_transition_is_rejected_and_writes_no_history()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var act = async () => await service.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, "سبب طويل بما يكفي للإغلاق", null);

        var thrown = await act.Should().ThrowAsync<DomainException>();
        thrown.Which.Message.Should().Contain("غير مسموح", "الرفض يشرح المسموح جدول القواعد (R-01)");
        thrown.Which.Message.Should().Contain("UnderReview", "الحالة البديلة الوحيدة من New");

        var incident = await _database.DbContext.Incidents.SingleAsync(i => i.Id == incidentId);
        incident.Status.Should().Be(IncidentStatus.New, "لا تغيير عند الرفض");

        var historyCount = await _database.DbContext.IncidentStatusHistory
            .CountAsync(h => h.IncidentId == incidentId);
        historyCount.Should().Be(0, "لا يُكتب سجل عند انتقال مرفوض");
    }

    [DatabaseFact]
    public async Task T21_valid_path_transitions_write_ordered_history_rows()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var path = new[]
        {
            IncidentStatus.UnderReview,
            IncidentStatus.Verifying,
            IncidentStatus.Confirmed,
            IncidentStatus.Assessing,
            IncidentStatus.Responding,
        };

        foreach (var to in path)
        {
            var view = await service.TransitionAsync(adminId, incidentId, to, null, null);
            view.Status.Should().Be(to);
        }

        var history = await _database.DbContext.IncidentStatusHistory
            .Where(h => h.IncidentId == incidentId)
            .OrderBy(h => h.ChangedAt)
            .ToListAsync();

        history.Should().HaveCount(path.Length, "كل انتقال سطر جديد لا تعديل للسابق (R-04)");
        history[0].FromStatus.Should().Be(IncidentStatus.New);
        history[^1].ToStatus.Should().Be(IncidentStatus.Responding);
        history.Should().OnlyContain(h => h.ChangedByUsername == "it.bootstrap");

        for (var i = 1; i < history.Count; i++)
        {
            history[i].FromStatus.Should().Be(history[i - 1].ToStatus, "سلسلة متصلة بلا فجوات");
        }
    }

    [DatabaseFact]
    public async Task T05_severity_change_requires_reason_and_is_audited_not_a_transition()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var noReason = async () => await service.ChangeSeverityAsync(
            adminId, incidentId, SeverityLevel.Critical, "  ");
        (await noReason.Should().ThrowAsync<DomainException>())
            .WithMessage("*سبب*");

        var updated = await service.ChangeSeverityAsync(
            adminId, incidentId, SeverityLevel.Critical, "امتداد التلوّث إلى حي سكني");
        updated.Severity.Should().Be(SeverityLevel.Critical);

        var audit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "incident.severity_changed" && a.EntityId == incidentId.ToString())
            .SingleAsync();
        audit.Reason.Should().Be("امتداد التلوّث إلى حي سكني", "R-05: سبب التغيير مدوَّن");
        audit.Before.Should().Contain("Medium");
        audit.After.Should().Contain("Critical");

        var historyCount = await _database.DbContext.IncidentStatusHistory
            .CountAsync(h => h.IncidentId == incidentId);
        historyCount.Should().Be(0, "تغيير الخطورة ليس انتقال حالة (R-05)");
    }

    [DatabaseFact]
    public async Task R02_normal_close_requires_long_reason_and_records_it()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();
        await DriveToAsync(adminId, incidentId, IncidentStatus.AwaitingFinalReview);

        var shortReason = async () => await service.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, "سبب", null);
        (await shortReason.Should().ThrowAsync<DomainException>())
            .WithMessage("*10 أحرف*");

        var reason = "استُوفيت المتطلبات وانتهت إعادة الخدمات";
        var closed = await service.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, reason, null);

        closed.Status.Should().Be(IncidentStatus.Closed);
        closed.ClosedAt.Should().NotBeNull();
        closed.CloseReason.Should().Be(reason);

        var incident = await _database.DbContext.Incidents.SingleAsync(i => i.Id == incidentId);
        incident.ClosedAt.Should().NotBeNull();

        var overrideAudits = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "incident.close_override" && a.EntityId == incidentId.ToString());
        overrideAudits.Should().Be(0, "الإغلاق الاعتيادي من المراجعة النهائية ليس استثنائياً (R-06)");
    }

    [DatabaseFact]
    public async Task R06_exceptional_close_requires_override_permission_and_is_audited()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var incidentId = await CreateIncidentAsync();
        await DriveToAsync(adminId, incidentId, IncidentStatus.Responding);

        var reason = "إغلاق استثنائي بتوافق الجهات وأدب الملف";

        // reports_officer يملك incident.view/transition لكن ليس close_override — يُرفض باسم الصلاحية.
        var unauthorized = async () => await service.TransitionAsync(
            officerId, incidentId, IncidentStatus.Closed, reason, null);
        var thrown = await unauthorized.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("incident.close_override");

        var denialAudits = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied"
                && a.UserId == officerId
                && a.EntityId == "incident.close_override");
        denialAudits.Should().Be(1, "محاولة الإغلاق الاستثنائي غير المخولة مدوَّنة");

        // ومسؤول النظام (له close_override) يُنفّذه فيظهر في التدقيق (R-06).
        var closed = await service.TransitionAsync(adminId, incidentId, IncidentStatus.Closed, reason, null);
        closed.Status.Should().Be(IncidentStatus.Closed);

        var overrideAudit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "incident.close_override" && a.EntityId == incidentId.ToString())
            .SingleAsync();
        overrideAudit.UserId.Should().Be(adminId);
        overrideAudit.Reason.Should().Be(reason);
        overrideAudit.Before.Should().Contain("Responding");
        overrideAudit.After.Should().Contain("Closed");
    }

    [DatabaseFact]
    public async Task R03_reopen_requires_reason_and_clears_closure()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync(
            IncidentStatus.Closed, closeReason: "إغلاق سابق موثّق بالكامل");

        var noReason = async () => await service.TransitionAsync(
            adminId, incidentId, IncidentStatus.Reopened, null, null);
        (await noReason.Should().ThrowAsync<DomainException>())
            .WithMessage("*سبب*");

        var reopened = await service.TransitionAsync(
            adminId, incidentId, IncidentStatus.Reopened, "مستجد: ارتفاع منسوب التلوّث مجدداً", null);

        reopened.Status.Should().Be(IncidentStatus.Reopened);
        reopened.ClosedAt.Should().BeNull();
        reopened.CloseReason.Should().BeNull();
        reopened.ReopenReason.Should().Be("مستجد: ارتفاع منسوب التلوّث مجدداً");

        // والحالات المفتوحة بعد إعادة الفتح تشمل التحقق (يُدار المستجد في دورة جديدة).
        var verifying = await service.TransitionAsync(adminId, incidentId, IncidentStatus.Verifying, null, null);
        verifying.Status.Should().Be(IncidentStatus.Verifying);
    }

    [DatabaseFact]
    public async Task Transition_without_any_permission_fails_on_view_first()
    {
        var service = CreateService();
        var bareUserId = await CreateBareUserAsync();
        var incidentId = await CreateIncidentAsync();

        var act = async () => await service.TransitionAsync(
            bareUserId, incidentId, IncidentStatus.UnderReview, null, null);

        var thrown = await act.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("incident.view",
            "أي مُحوِّل يجب أن يرى الحادث أولاً — الفضفاض هنا أضيق فرصة تجاوز");
    }

    /// <summary>يقود الحادث على المسار الاعتيادي حتى الحالة المستهدفة (قواعد الجدول).</summary>
    private async Task DriveToAsync(Guid actorId, Guid incidentId, IncidentStatus target)
    {
        var service = CreateService();
        var path = new[]
        {
            IncidentStatus.UnderReview,
            IncidentStatus.Verifying,
            IncidentStatus.Confirmed,
            IncidentStatus.Assessing,
            IncidentStatus.AwaitingApproval,
            IncidentStatus.Responding,
            IncidentStatus.FieldMonitoring,
            IncidentStatus.UnderControl,
            IncidentStatus.Recovering,
            IncidentStatus.AwaitingFinalReview,
            IncidentStatus.Closed,
        };

        var current = IncidentStatus.New;
        foreach (var next in path)
        {
            if (current == target)
            {
                break;
            }

            await service.TransitionAsync(actorId, incidentId, next, null, null);
            current = next;
        }

        current.Should().Be(target);
    }

    private async Task<Guid> CreateIncidentAsync(
        IncidentStatus status = IncidentStatus.New,
        string? closeReason = null)
    {
        var now = DateTimeOffset.UtcNow;
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"INC-2026-T{Guid.NewGuid():N}"[..23],
            Title = $"حادث اختبار دورة {Guid.NewGuid():N}",
            Description = "وصف تجريبي كافٍ للاختبارات — لا يُستخدم في الإنتاج.",
            Severity = SeverityLevel.Medium,
            Status = status,
            DiscoveredAt = now,
            CreatedAt = now,
            ClosedAt = status == IncidentStatus.Closed ? now : null,
            CloseReason = status == IncidentStatus.Closed ? closeReason : null,
        };

        _database.DbContext.Incidents.Add(incident);
        await _database.DbContext.SaveChangesAsync();
        return incident.Id;
    }

    private async Task<Guid> CreateUserInRoleAsync(string roleCode)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم اختبار دورة الحوادث",
            PasswordHash = PasswordHasher.Hash("Lifecycle#User2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);

        var roleId = await _database.DbContext.Roles
            .Where(r => r.Code == roleCode)
            .Select(r => r.Id)
            .SingleAsync();
        _database.DbContext.UserRoles.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = roleId,
            AssignedAt = DateTimeOffset.UtcNow,
        });

        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Guid> CreateBareUserAsync()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات دورة",
            PasswordHash = PasswordHasher.Hash("Bare#Lifecycle2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);
        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }
}
