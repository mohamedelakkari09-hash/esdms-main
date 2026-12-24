using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Attachments;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// T-15 (صحة المرفقات) على PostgreSQL حقيقي: PDF كبير يُقبل ضمن الحد، وملف تنفيذي
/// مُغيَّر امتداده يُرفض بفحص المحتوى (Magic bytes) لا الامتداد، وما يتجاوز الحد
/// المعدَّل في <c>system_settings</c> يُرفض — والحدود تُقرأ وقت الرفع لا من رقم
/// ثابت في الكود. جذر التخزين مجلد مؤقت لكل صف يُنظَّف بعده.
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class AttachmentServiceTests : IDisposable
{
    private readonly EcdmsTestDatabase _database;
    private readonly string _storageRoot;

    public AttachmentServiceTests(EcdmsTestDatabase database)
    {
        _database = database;
        _storageRoot = Path.Combine(Path.GetTempPath(), "ecdms-attachments-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_storageRoot))
        {
            Directory.Delete(_storageRoot, recursive: true);
        }
    }

    private AttachmentService CreateService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext),
        _storageRoot);

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    private async Task<Guid> CreateIncidentAsync()
    {
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"INC-2026-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
            Title = "حادثة اختبار مرفقات",
            Description = "وصف مختبر للمرفقات",
            Severity = SeverityLevel.Medium,
            Status = IncidentStatus.Confirmed,
            IncidentTypeId = await _database.DbContext.IncidentTypes.Select(t => t.Id).FirstAsync(),
            DiscoveredAt = DateTimeOffset.UtcNow,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = (await AdminIdAsync()),
        };
        _database.DbContext.Incidents.Add(incident);
        await _database.DbContext.SaveChangesAsync();
        return incident.Id;
    }

    /// <summary>مسار الملف الفعلي على القرص من صف المرفق في القاعدة.</summary>
    private async Task<string> StoredAbsolutePathAsync(Guid attachmentId)
    {
        var row = await _database.DbContext.Attachments
            .AsNoTracking()
            .SingleAsync(a => a.Id == attachmentId);
        return Path.Combine(_storageRoot, row.StoredPath);
    }

    /// <summary>PDF بحجم معيّن بالضبط: بايتات %PDF- ثم حشو نصي — محتوى حقيقي لا امتداد فقط.</summary>
    private static MemoryStream FakePdf(long totalBytes)
    {
        var header = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n");
        var stream = new MemoryStream();
        stream.Write(header);

        var filler = new byte[1024];
        Array.Fill(filler, (byte)'x');
        while (stream.Length + filler.Length <= totalBytes)
        {
            stream.Write(filler);
        }

        var remainder = (int)(totalBytes - stream.Length);
        if (remainder > 0)
        {
            stream.Write(filler, 0, remainder);
        }

        stream.Position = 0;
        return stream;
    }

    [DatabaseFact]
    public async Task T15_pdf_within_limit_is_accepted_with_content_derived_metadata()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        // 2MB — ضمن الحد الافتراضي 10MB (T-15: «PDF 2MB يُقبل»).
        await using var pdf = FakePdf(2L * 1024 * 1024);
        var saved = await service.SaveAsync(
            adminId, Attachment.OwnerIncident, incidentId, "تقرير-معاينة.pdf", pdf);

        saved.MimeType.Should().Be("application/pdf", "النوع من المحتوى Magic bytes لا من الامتداد");
        saved.ScanStatus.Should().Be("Accepted");
        saved.SizeBytes.Should().Be(2L * 1024 * 1024);
        saved.Sha256.Should().HaveLength(64);

        // الامتداد المخزَّن مشتق من النوع المستنتج لا من اسم الملف.
        var absolute = await StoredAbsolutePathAsync(saved.Id);
        absolute.Should().EndWith(".pdf");
        File.Exists(absolute).Should().BeTrue("الصف يشير إلى ملفاً حقيقياً على القرص");
        new FileInfo(absolute).Length.Should().Be(2L * 1024 * 1024);

        var list = await service.ListAsync(adminId, Attachment.OwnerIncident, incidentId);
        list.Should().ContainSingle(a => a.Id == saved.Id);
    }

    [DatabaseFact]
    public async Task T15_executable_renamed_to_pdf_is_rejected_by_content_not_extension()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        // PE executable (MZ…) مُسمّى .pdf — الفحص على المحتوى يرفضه (T-15).
        var exeBytes = new byte[4096];
        exeBytes[0] = 0x4D; // M
        exeBytes[1] = 0x5A; // Z
        await using var exeStream = new MemoryStream(exeBytes);

        var act = async () => await service.SaveAsync(
            adminId, Attachment.OwnerIncident, incidentId, "installer.pdf", exeStream);
        (await act.Should().ThrowAsync<DomainException>())
            .WithMessage("*Magic bytes*", "الملف مُغيَّر امتداده والفحص على المحتوى");

        // لا صف ولا ملف مخزَّن بعد الرفض.
        (await _database.DbContext.Attachments
            .CountAsync(a => a.OwnerId == incidentId)).Should().Be(0, "لا يُحفظ مرفق مرفوض");
        Directory.Exists(_storageRoot)
            .Should().BeFalse("لا يُنشأ مجلد تخزين إن لم يُقبل أي مرفق");

        // الرفض مدوَّن في التدقيق باسم الفعل والسبب.
        var rejected = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "attachment.rejected")
            .OrderByDescending(a => a.At)
            .FirstAsync();
        rejected.Reason.Should().Contain("غير معروف");
        rejected.UserId.Should().Be(adminId);
    }

    [DatabaseFact]
    public async Task T15_file_over_configured_limit_is_rejected_and_limit_is_read_from_settings()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        // ضبط الحد على 1MB في الإعدادات الفعلية — الحد يُقرأ وقت الرفع لا من الكود.
        var setting = await _database.DbContext.SystemSettings
            .SingleAsync(s => s.Key == "attachments.max_mb");
        var original = setting.ValueJson;
        setting.ValueJson = "1";
        await _database.DbContext.SaveChangesAsync();

        try
        {
            // 2MB يتجاوز الحد المعدَّل = رفض برسالة تحمل الرقم.
            await using var pdf = FakePdf(2L * 1024 * 1024);
            var act = async () => await service.SaveAsync(
                adminId, Attachment.OwnerIncident, incidentId, "كبير.pdf", pdf);
            (await act.Should().ThrowAsync<DomainException>())
                .WithMessage("*1*ميجابايت*", "الرسالة تحمل الحد الفعلي من الإعدادات");

            // ما دون الحد يُقبل — نفس الملفات والخدمة، الحد وحده تغيّر.
            await using var small = FakePdf(512 * 1024);
            var saved = await service.SaveAsync(
                adminId, Attachment.OwnerIncident, incidentId, "صغير.pdf", small);
            saved.ScanStatus.Should().Be("Accepted");
        }
        finally
        {
            setting.ValueJson = original;
            await _database.DbContext.SaveChangesAsync();
        }
    }

    [DatabaseFact]
    public async Task T15_unknown_owner_is_rejected_and_bare_user_is_forbidden()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        // مرفق لسجل غير موجود = رفض (لا مرفق يتيم).
        await using var pdf = FakePdf(1024);
        var missingOwner = async () => await service.SaveAsync(
            adminId, Attachment.OwnerIncident, Guid.NewGuid(), "أوفى.pdf", pdf);
        (await missingOwner.Should().ThrowAsync<DomainException>())
            .WithMessage("*غير موجود*");

        // نوع مالك غير مدعوم = رفض برسالة تذكر الأنواع.
        var incidentId = await CreateIncidentAsync();
        await using var pdf2 = FakePdf(1024);
        var badKind = async () => await service.SaveAsync(
            adminId, "لا-ملك", incidentId, "x.pdf", pdf2);
        (await badKind.Should().ThrowAsync<DomainException>())
            .WithMessage("*غير مدعوم*");

        // مستخدم بلا attachment.upload = ForbiddenException مدوَّنة في التدقيق.
        var bare = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحية رفع",
            PasswordHash = PasswordHasher.Hash("Bare#Attachments2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(bare);
        await _database.DbContext.SaveChangesAsync();

        await using var pdf3 = FakePdf(1024);
        var forbidden = async () => await service.SaveAsync(
            bare.Id, Attachment.OwnerIncident, incidentId, "ممنوع.pdf", pdf3);
        (await forbidden.Should().ThrowAsync<ForbiddenException>())
            .WithMessage("*attachment.upload*");
    }

    [DatabaseFact]
    public async Task T15_delete_removes_file_and_row_with_audit_trail()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        await using var pdf = FakePdf(2048);
        var saved = await service.SaveAsync(
            adminId, Attachment.OwnerIncident, incidentId, "يُحذف.pdf", pdf);

        var absolute = await StoredAbsolutePathAsync(saved.Id);
        File.Exists(absolute).Should().BeTrue();

        await service.DeleteAsync(adminId, saved.Id);

        File.Exists(absolute).Should().BeFalse("الحذف يزيل الملف من القرص");
        (await _database.DbContext.Attachments.FindAsync(saved.Id)).Should().BeNull("والصف أيضاً");

        var audit = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "attachment.deleted" && a.EntityId == saved.Id.ToString())
            .ToListAsync();
        audit.Should().NotBeEmpty("حذف المرفق إجراء إداري مدوَّن");
        var before = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(audit[0].Before!);
        before.GetProperty("FileName").GetString().Should().Be("يُحذف.pdf");
    }
}
