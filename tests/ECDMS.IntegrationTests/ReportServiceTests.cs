using System.Text.RegularExpressions;
using ECDMS.Application.Identity;
using ECDMS.Application.Reports;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Reports;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// دورة البلاغ على PostgreSQL حقيقي — سيناريوهات القبول T-01 (إنشاء بقيد تحقق ورقم فريد)،
/// T-17 (اقتراح النظائر دون منع صامت)، T-02 (تحويل إلى حادث ومنع التحويل المكرر)،
/// T-03 (رابطان لبلاغين بحادث واحد ورفض المكرر) — وكلها خلف report.* مع تدوين الرفض.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class ReportServiceTests
{
    private readonly EcdmsTestDatabase _database;

    public ReportServiceTests(EcdmsTestDatabase database) => _database = database;

    private ReportService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    [DatabaseFact]
    public async Task T01_Create_report_gets_unique_reference_and_is_audited()
    {
        var service = CreateService();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var typeId = await TypeIdAsync("spill");

        var first = await service.CreateAsync(officerId, ValidRequest(typeId, "أول"));
        var second = await service.CreateAsync(officerId, ValidRequest(typeId, "ثاني"));

        first.Report.ReferenceNo.Should().MatchRegex(@"^RPT-\d{4}-\d{4}$");
        second.Report.ReferenceNo.Should().MatchRegex(@"^RPT-\d{4}-\d{4}$");
        second.Report.ReferenceNo.Should().NotBe(first.Report.ReferenceNo, "أرقام مرجعية متفردة داخل المعاملة");
        first.Report.VerificationStatus.Should().Be(ReportVerificationStatus.Received);
        first.Report.CompletenessScore.Should().BeGreaterThan(40, "الوصف والنوع مكتملان مع إحداثيات وعنوان");

        var createdAudit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "report.created" && a.EntityId == first.Report.Id.ToString())
            .SingleAsync();
        createdAudit.UserId.Should().Be(officerId, "القيد باسم المُبلِّغ المنفّذ");
        createdAudit.After.Should().Contain(first.Report.ReferenceNo);
    }

    [DatabaseFact]
    public async Task T01_Create_rejects_missing_description_type_and_unknown_channel()
    {
        var service = CreateService();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var typeId = await TypeIdAsync("spill");

        var noDescription = async () => await service.CreateAsync(officerId,
            ValidRequest(typeId, "بدون وصف") with { Description = "   " });
        (await noDescription.Should().ThrowAsync<DomainException>())
            .WithMessage("*وصف البلاغ مطلوب*");

        var unknownType = async () => await service.CreateAsync(officerId,
            ValidRequest(Guid.NewGuid(), "نوع مجهول"));
        (await unknownType.Should().ThrowAsync<DomainException>())
            .WithMessage("*نوع الأزمة*");

        var unknownChannel = async () => await service.CreateAsync(officerId,
            ValidRequest(typeId, "قناة مجهولة") with { Channel = "NoSuchChannel" });
        (await unknownChannel.Should().ThrowAsync<DomainException>())
            .WithMessage("*قناة استقبال غير معروفة*");

        // والمرفوض لا يترك بلاغاً نصف مُنشأ.
        (await _database.DbContext.Reports
            .CountAsync(r => r.Description.Contains("نوع مجهول")))
            .Should().Be(0);
    }

    [DatabaseFact]
    public async Task T17_similar_report_is_suggested_but_never_blocked()
    {
        var service = CreateService();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var typeId = await TypeIdAsync("water_contamination");

        // حقلان متطابقان عمدتاً: الوصف والعنوان نصا الاختبار نفسه.
        var request = new CreateReportRequest(
            "Hotline",
            "مواطن",
            "0911111111",
            typeId,
            "تلوّث مياه يظهر في نهر الخيس",
            "جسر الخيس الشرقي",
            32.89m,
            13.18m);

        var first = await service.CreateAsync(officerId, request);
        first.SimilarReports.Should().BeEmpty("لا نظائر قبل أول إنشاء");

        var second = await service.CreateAsync(officerId, request);

        second.Report.Should().NotBeNull("مطابقة النظائر لا تمنع التسجيل أبداً (T-17)");
        second.SimilarReports.Should().Contain(
            r => r.ReferenceNo == first.Report.ReferenceNo,
            "المشغّل يُقترح له النظير ليقرر الربط المبرَّر بنفسه");
    }

    [DatabaseFact]
    public async Task Permission_denied_for_report_create_without_grant_and_denial_audited()
    {
        var service = CreateService();
        var bareUserId = await CreateBareUserAsync();
        var typeId = await TypeIdAsync("spill");

        var act = async () => await service.CreateAsync(bareUserId, ValidRequest(typeId, "بلا صلاحية"));

        var thrown = await act.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("report.create");

        var denials = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied"
                && a.UserId == bareUserId
                && a.EntityId == "report.create");
        denials.Should().Be(1, "رفض الإنشاء يُدوَّن باسم المنفّذ والصلاحية");
    }

    [DatabaseFact]
    public async Task T02_convert_creates_incident_and_blocks_double_conversion()
    {
        var service = CreateService();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var officerUsername = await _database.DbContext.Users
            .Where(u => u.Id == officerId).Select(u => u.Username).SingleAsync();
        var typeId = await TypeIdAsync("spill");

        var report = await service.CreateAsync(officerId, ValidRequest(typeId, "للتحويل"));
        await service.StartReviewAsync(officerId, report.Report.Id);
        await service.DecideAsync(officerId, report.Report.Id, ReportDecision.Verified, null);

        var converted = await service.ConvertToIncidentAsync(
            officerId,
            report.Report.Id,
            new ConvertReportRequest("تسرّب مادة خطرة عند محطة المياه", SeverityLevel.High, null, null, null, null));

        converted.IncidentId.Should().NotBeNull();
        converted.IncidentReferenceNo.Should().MatchRegex(@"^INC-\d{4}-\d{4}$");

        var link = await _database.DbContext.ReportIncidents
            .SingleAsync(x => x.ReportId == report.Report.Id);
        link.LinkKind.Should().Be("Converted");
        link.IncidentId.Should().Be(converted.IncidentId!.Value);

        var birth = await _database.DbContext.IncidentStatusHistory
            .Where(h => h.IncidentId == converted.IncidentId!.Value)
            .SingleAsync();
        birth.FromStatus.Should().Be(IncidentStatus.New);
        birth.ToStatus.Should().Be(IncidentStatus.Confirmed);
        birth.ChangedByUsername.Should().Be(officerUsername);
        birth.Reason.Should().Contain(report.Report.ReferenceNo);

        // التحويل المكرر = رفض صريح (استعلام تفرد منطقي معلن لا صمت).
        var repeat = async () => await service.ConvertToIncidentAsync(
            officerId,
            report.Report.Id,
            new ConvertReportRequest("عنوان آخر للتجربة", SeverityLevel.Low, null, null, null, null));
        (await repeat.Should().ThrowAsync<DomainException>())
            .WithMessage("*مسبقاً*");

        // والتحويل قبل التحقق = مرفوض.
        var fresh = await service.CreateAsync(officerId, ValidRequest(typeId, "قبل التحقق"));
        var early = async () => await service.ConvertToIncidentAsync(
            officerId,
            fresh.Report.Id,
            new ConvertReportRequest("عنوان مبكر جداً للتجربة", SeverityLevel.Low, null, null, null, null));
        (await early.Should().ThrowAsync<DomainException>())
            .WithMessage("*متحققاً منه*");
    }

    [DatabaseFact]
    public async Task T03_link_two_reports_to_one_incident_and_reject_duplicate()
    {
        var service = CreateService();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var typeId = await TypeIdAsync("flood");

        var first = await service.CreateAsync(officerId, ValidRequest(typeId, "الرابط الأول"));
        await service.StartReviewAsync(officerId, first.Report.Id);
        await service.DecideAsync(officerId, first.Report.Id, ReportDecision.Verified, null);
        var converted = await service.ConvertToIncidentAsync(
            officerId,
            first.Report.Id,
            new ConvertReportRequest("فيضان شارع الرئيسي", SeverityLevel.Medium, null, null, null, null));

        var second = await service.CreateAsync(officerId, ValidRequest(typeId, "الرابط الثاني"));
        await service.StartReviewAsync(officerId, second.Report.Id);

        var linked = await service.LinkToIncidentAsync(
            officerId, second.Report.Id, converted.IncidentId!.Value);

        linked.VerificationStatus.Should().Be(ReportVerificationStatus.Linked);
        linked.IncidentReferenceNo.Should().Be(converted.IncidentReferenceNo);

        var links = await _database.DbContext.ReportIncidents
            .Where(x => x.IncidentId == converted.IncidentId!.Value)
            .OrderBy(x => x.LinkKind)
            .ToListAsync();
        links.Should().HaveCount(2, "رابطان N:M: Converted من الأول و Related من الثاني");
        links.Select(x => x.LinkKind).Should().BeEquivalentTo(["Converted", "Related"]);

        // الرابط المكرر لنفس البلاغ والحادث = رفض.
        var duplicate = async () => await service.LinkToIncidentAsync(
            officerId, second.Report.Id, converted.IncidentId!.Value);
        (await duplicate.Should().ThrowAsync<DomainException>())
            .WithMessage("*مكرر*");
    }

    [DatabaseFact]
    public async Task Reject_decision_requires_reason_and_keeps_report_visible()
    {
        var service = CreateService();
        var officerId = await CreateUserInRoleAsync("reports_officer");
        var typeId = await TypeIdAsync("road_damage");

        var report = await service.CreateAsync(officerId, ValidRequest(typeId, "للرفض"));
        await service.StartReviewAsync(officerId, report.Report.Id);

        var noReason = async () => await service.DecideAsync(
            officerId, report.Report.Id, ReportDecision.Rejected, "  ");
        (await noReason.Should().ThrowAsync<DomainException>())
            .WithMessage("*يوجب سبباً*");

        var rejected = await service.DecideAsync(
            officerId, report.Report.Id, ReportDecision.Rejected, "الوصف لا يطابق ملاحظات المعاينة");

        rejected.VerificationStatus.Should().Be(ReportVerificationStatus.Rejected);
        rejected.DecisionReason.Should().Be("الوصف لا يطابق ملاحظات المعاينة");

        var listed = await service.ListAsync(officerId);
        listed.Should().Contain(r => r.Id == report.Report.Id,
            "المرفوض يبقى معروضاً بقراره — لا حذف ولا إخفاء صامت");
    }

    /// <summary>طلب إنشاء صحيح بحقول واقعية — الوصف/النوع شرطا التحقق (T-01).</summary>
    private static CreateReportRequest ValidRequest(Guid typeId, string tag) =>
        new(
            "Phone",
            "مبلِّغ الاختبار",
            "0912345678",
            typeId,
            $"بلاغ اختباري بحقل {tag} — وصف كافٍ للاختبار",
            $"شارع الاختبار {tag}",
            32.881234m,
            13.192345m);

    private async Task<Guid> TypeIdAsync(string code) =>
        await _database.DbContext.IncidentTypes
            .Where(t => t.Code == code)
            .Select(t => t.Id)
            .SingleAsync();

    private async Task<Guid> CreateUserInRoleAsync(string roleCode)
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم اختبار البلاغات",
            PasswordHash = PasswordHasher.Hash("Reports#User2026"),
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
            FullName = "مستخدم بلا صلاحيات بلاغ",
            PasswordHash = PasswordHasher.Hash("Bare#Reports2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);
        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }
}
