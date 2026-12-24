using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace ECDMS.Infrastructure.Administration;

/// <summary>
/// تنفيذ <see cref="IDemoDataService"/> — بذر وتنظيف البيانات التجريبية خلف <c>demo.seed</c>.
/// السجلات المُنشأة تُحمل <c>IsDemo = true</c> وتُحذف دفعة واحدة عبر <c>WHERE is_demo = true</c>
/// حتى لا تختلط بالبيانات التشغيلية الحقيقية (الفجوة T-23).
/// </summary>
public sealed class DemoDataService : IDemoDataService
{
    private const string DemoPermission = "demo.seed";
    private const string DemoUserUsername = "demo_user";

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public DemoDataService(
        EcdmsDbContext dbContext,
        IPermissionService permissions,
        IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<bool> HasDemoDataAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.Users.AnyAsync(u => u.IsDemo, cancellationToken)
            || await _dbContext.Incidents.AnyAsync(i => i.IsDemo, cancellationToken)
            || await _dbContext.Reports.AnyAsync(r => r.IsDemo, cancellationToken);
    }

    public async Task<DemoSeedResult> SeedAsync(Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, DemoPermission, cancellationToken);

        if (await HasDemoDataAsync(cancellationToken))
        {
            return new DemoSeedResult(0, 0, 0, true);
        }

        var demoUserPassword = Environment.GetEnvironmentVariable("ECDMS_DEMO_PASSWORD");
        if (string.IsNullOrEmpty(demoUserPassword))
        {
            throw new InvalidOperationException(
                "Set ECDMS_DEMO_PASSWORD to a strong password before seeding demo data.");
        }

        CredentialsPolicy.EnsureValidPassword(demoUserPassword);

        var now = DateTimeOffset.UtcNow;

        var demoUser = new User
        {
            Id = Guid.NewGuid(),
            Username = DemoUserUsername,
            FullName = "مستخدم تجريبي",
            PasswordHash = PasswordHasher.Hash(demoUserPassword),
            IsActive = true,
            IsDemo = true,
            CreatedAt = now,
            CreatedBy = actorUserId,
        };
        _dbContext.Users.Add(demoUser);

        var incident1 = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = "INC-DEMO-0001",
            Title = "حادث تجريبي — تسرب مواد خطرة",
            Description = "بلاغ تجريبي لغرض التحقق من الشاشات والتقارير.",
            Severity = SeverityLevel.High,
            Status = IncidentStatus.New,
            DiscoveredAt = now,
            DepartmentId = null,
            ResponsibleUserId = demoUser.Id,
            IsDemo = true,
            CreatedAt = now,
            CreatedBy = demoUser.Id,
        };
        var incident2 = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = "INC-DEMO-0002",
            Title = "حادث تجريبي — انقطاع خدمة مياه",
            Description = "سجل تجريبي ثانٍ لغرض الاختبار.",
            Severity = SeverityLevel.Medium,
            Status = IncidentStatus.Responding,
            DiscoveredAt = now.AddHours(-2),
            DepartmentId = null,
            ResponsibleUserId = demoUser.Id,
            IsDemo = true,
            CreatedAt = now.AddHours(-2),
            CreatedBy = demoUser.Id,
        };
        _dbContext.Incidents.Add(incident1);
        _dbContext.Incidents.Add(incident2);

        var report1 = new IncidentReport
        {
            Id = Guid.NewGuid(),
            ReferenceNo = "RPT-DEMO-0001",
            ReceivedAt = now.AddHours(-5),
            Channel = "phone",
            ReporterName = "مُبلّغ تجريبي",
            ReporterContact = "00000000",
            Description = "بلاغ تجريبي مرتبط بالحادث الأوّل.",
            VerificationStatus = ReportVerificationStatus.Verified,
            IncidentId = incident1.Id,
            IsDemo = true,
            CreatedAt = now.AddHours(-5),
            CreatedBy = demoUser.Id,
        };
        var report2 = new IncidentReport
        {
            Id = Guid.NewGuid(),
            ReferenceNo = "RPT-DEMO-0002",
            ReceivedAt = now.AddHours(-3),
            Channel = "email",
            ReporterName = "مُبلّغ تجريبي ثانٍ",
            ReporterContact = "11111111",
            Description = "بلاغ تجريبي غير مرتبط.",
            VerificationStatus = ReportVerificationStatus.Received,
            IsDemo = true,
            CreatedAt = now.AddHours(-3),
            CreatedBy = demoUser.Id,
        };
        _dbContext.Reports.Add(report1);
        _dbContext.Reports.Add(report2);

        await _audit.WriteAsync(new AuditEntry(
            "demo.data_seeded",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "DemoData",
            null,
            null,
            JsonSerializer.Serialize(new { Users = 1, Incidents = 2, Reports = 2 }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return new DemoSeedResult(1, 2, 2, false);
    }

    public async Task<int> PurgeAsync(Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, DemoPermission, cancellationToken);

        var demoUserIds = await _dbContext.Users.Where(u => u.IsDemo).Select(u => u.Id).ToListAsync(cancellationToken);
        var demoIncidentIds = await _dbContext.Incidents.Where(i => i.IsDemo).Select(i => i.Id).ToListAsync(cancellationToken);
        var demoReportIds = await _dbContext.Reports.Where(r => r.IsDemo).Select(r => r.Id).ToListAsync(cancellationToken);

        int deleted = 0;

        // الأبناء قبل الآباء لاحترام قيود المفاتيح الخارجية.
        // مستخدمون.
        deleted += await _dbContext.UserRoles.Where(ur => demoUserIds.Contains(ur.UserId)).ExecuteDeleteAsync(cancellationToken);
        deleted += await _dbContext.UserSessions.Where(s => demoUserIds.Contains(s.UserId)).ExecuteDeleteAsync(cancellationToken);
        // حوادث.
        deleted += await _dbContext.IncidentStatusHistory.Where(h => demoIncidentIds.Contains(h.IncidentId)).ExecuteDeleteAsync(cancellationToken);
        deleted += await _dbContext.RiskAssessments.Where(a => demoIncidentIds.Contains(a.IncidentId)).ExecuteDeleteAsync(cancellationToken);
        deleted += await _dbContext.ReportIncidents.Where(ri => demoIncidentIds.Contains(ri.IncidentId)).ExecuteDeleteAsync(cancellationToken);
        // بلاغات (تُشير إلى حوادث ومستخدمين) — تُحذف قبل كل من الحوادث والمستخدمين.
        deleted += await _dbContext.ReportIncidents.Where(ri => demoReportIds.Contains(ri.ReportId)).ExecuteDeleteAsync(cancellationToken);
        deleted += await _dbContext.Reports.Where(r => r.IsDemo).ExecuteDeleteAsync(cancellationToken);
        // حوادث (تُشير إلى مستخدمين عبر ResponsibleUserId) — تُحذف قبل المستخدمين.
        deleted += await _dbContext.Incidents.Where(i => i.IsDemo).ExecuteDeleteAsync(cancellationToken);
        // مستخدمون — آخرًا.
        deleted += await _dbContext.Users.Where(u => u.IsDemo).ExecuteDeleteAsync(cancellationToken);

        await _audit.WriteAsync(new AuditEntry(
            "demo.data_purged",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "DemoData",
            null,
            JsonSerializer.Serialize(new { Deleted = deleted }),
            null,
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return deleted;
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);
}
