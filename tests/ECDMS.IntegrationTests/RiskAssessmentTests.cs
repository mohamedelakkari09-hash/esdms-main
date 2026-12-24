using ECDMS.Application.Identity;
using ECDMS.Application.Risk;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Risk;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// تقييم المخاطر على PostgreSQL حقيقي: نتيجة آلية موزونة على 100 من معايير البذر،
/// إبطال التقييم السابق عند الأحدث، رفض اليدوي بلا سبب تجاوز، واعتماد مرة واحدة
/// خلف risk.approve.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class RiskAssessmentTests
{
    private readonly EcdmsTestDatabase _database;

    public RiskAssessmentTests(EcdmsTestDatabase database) => _database = database;

    private RiskAssessmentService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    [DatabaseFact]
    public async Task Auto_score_is_weighted_on_100_and_newer_assessment_stales_older()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var fullMarks = new Dictionary<string, int>
        {
            ["population_exposure"] = 5,
            ["environmental_impact"] = 5,
            ["infra_criticality"] = 5,
            ["spread_potential"] = 5,
            ["expected_duration"] = 5,
            ["response_complexity"] = 5,
        };

        var first = await service.AssessAsync(adminId, incidentId, "Initial", fullMarks, null, null);
        first.AutoScore.Should().Be(100, "كل الدرجات القصوى = النتيجة القصوى");
        first.IsStale.Should().BeFalse();

        var zeros = fullMarks.ToDictionary(pair => pair.Key, _ => 0);
        var second = await service.AssessAsync(adminId, incidentId, "Field", zeros, null, null);
        second.AutoScore.Should().Be(0);
        second.IsStale.Should().BeFalse();

        var previous = await _database.DbContext.RiskAssessments
            .SingleAsync(a => a.Id == first.Id);
        previous.IsStale.Should().BeTrue("الأحدث يبطل السابق — آخر تقييم = الأحدث");

        var listed = await service.ListForIncidentAsync(adminId, incidentId);
        listed.Should().HaveCount(2);
        listed[0].Id.Should().Be(second.Id, "الأحدث أولاً");
    }

    [DatabaseFact]
    public async Task Manual_score_is_rejected_without_override_reason()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();
        var scores = new Dictionary<string, int> { ["population_exposure"] = 2 };

        var noReason = async () => await service.AssessAsync(
            adminId, incidentId, "Initial", scores, 90, null);
        (await noReason.Should().ThrowAsync<DomainException>())
            .WithMessage("*سبب تجاوز*");

        var documented = await service.AssessAsync(
            adminId, incidentId, "Initial", scores, 90, "خبرة المعاينة الميدانية تتجاوز الحساب الآلي");

        documented.ManualScore.Should().Be(90);
        documented.EffectiveScore.Should().Be(90, "المعتمَدة للعرض هي اليدوية إن وُجدت");
        documented.AutoScore.Should().BeLessThan(90, "النتيجة الآلية تبقى محسوبة للشفافية");
    }

    [DatabaseFact]
    public async Task Unknown_or_out_of_range_scores_are_rejected()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var unknown = async () => await service.AssessAsync(
            adminId, incidentId, "Initial", new Dictionary<string, int> { ["no_such_criterion"] = 3 }, null, null);
        (await unknown.Should().ThrowAsync<DomainException>())
            .WithMessage("*معيار غير معروف*");

        var outOfRange = async () => await service.AssessAsync(
            adminId, incidentId, "Initial", new Dictionary<string, int> { ["population_exposure"] = 9 }, null, null);
        (await outOfRange.Should().ThrowAsync<DomainException>())
            .WithMessage("*خارج النطاق*");
    }

    [DatabaseFact]
    public async Task Approve_requires_permission_and_works_exactly_once()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var bareUserId = await CreateBareUserAsync();
        var incidentId = await CreateIncidentAsync();

        var assessment = await service.AssessAsync(
            adminId, incidentId, "Initial", new Dictionary<string, int> { ["population_exposure"] = 3 }, null, null);

        var denied = async () => await service.ApproveAsync(bareUserId, assessment.Id);
        var thrown = await denied.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("risk.approve");

        var approved = await service.ApproveAsync(adminId, assessment.Id);
        approved.ApprovedBy.Should().Be(adminId);
        approved.ApprovedAt.Should().NotBeNull();

        var again = async () => await service.ApproveAsync(adminId, assessment.Id);
        (await again.Should().ThrowAsync<DomainException>())
            .WithMessage("*مسبقاً*");
    }

    private async Task<Guid> CreateIncidentAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"INC-2026-R{Guid.NewGuid():N}"[..23],
            Title = $"حادث اختبار مخاطر {Guid.NewGuid():N}",
            Description = "وصف تجريبي كافٍ لاختبارات التقييم.",
            Severity = SeverityLevel.High,
            Status = IncidentStatus.Assessing,
            DiscoveredAt = now,
            CreatedAt = now,
        };

        _database.DbContext.Incidents.Add(incident);
        await _database.DbContext.SaveChangesAsync();
        return incident.Id;
    }

    private async Task<Guid> CreateBareUserAsync()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات تقييم",
            PasswordHash = PasswordHasher.Hash("Bare#Risk2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);
        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }
}
