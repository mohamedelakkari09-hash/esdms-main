using ClosedXML.Excel;
using ECDMS.Application.Identity;
using ECDMS.Application.Reports;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Dashboard;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Reports;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// T-16 على PostgreSQL حقيقي: بناء تقرير من كتالوج 11 تقريراً، ومطابقة أرقام
/// Excel وPDF المصدَّرين **لحالة المصدر** (الخلال = الفشل)، وحالات الفشل الحدّية
/// (تقرير مجهول، فترة معكوسة، مستخدم بلا صلاحية التقرير).
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class ReportGenerationTests
{
    private readonly EcdmsTestDatabase _database;

    public ReportGenerationTests(EcdmsTestDatabase database) => _database = database;

    private ReportGenerationService CreateService()
    {
        var permissions = new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext));
        return new ReportGenerationService(_database.DbContext, permissions,
            new DashboardService(_database.DbContext, permissions));
    }

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    /// <summary>يحعل حادثاً واحداً معروفاً في فترة الاختبار ليستطيع التصدير تحمّله.</summary>
    private async Task<string> SeedIncidentAsync(Guid actorId)
    {
        var now = DateTimeOffset.UtcNow;
        var reference = $"INC-T16-{Guid.NewGuid():N}"[..17];

        _database.DbContext.Incidents.Add(new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = reference,
            Title = "حادث اختبار تصدير التقارير",
            Description = "وصف كافٍ لاختبار بناء تقرير الحوادث وتصديره (T-16).",
            Severity = SeverityLevel.High,
            Status = IncidentStatus.New,
            DiscoveredAt = now,
            CreatedAt = now,
            CreatedBy = actorId,
        });
        await _database.DbContext.SaveChangesAsync();

        return reference;
    }

    private async Task<Guid> CreateViewerAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = $"t16.viewer.{Guid.NewGuid():N}"[..28],
            FullName = "مشاهد اختبار التقارير",
            PasswordHash = PasswordHasher.Hash("T16#Viewer!2026"),
            IsActive = true,
            CreatedAt = now,
        };

        var viewerRoleId = await _database.DbContext.Roles
            .Where(r => r.Code == "viewer")
            .Select(r => r.Id)
            .SingleAsync();

        _database.DbContext.Users.Add(user);
        _database.DbContext.UserRoles.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = viewerRoleId,
            AssignedAt = now,
        });
        await _database.DbContext.SaveChangesAsync();

        return user.Id;
    }

    [DatabaseFact]
    public async Task T16_catalog_offers_at_least_ten_reports_with_permissions()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();

        var definitions = await service.ListDefinitionsAsync(adminId);

        definitions.Should().HaveCountGreaterThanOrEqualTo(10, "02 بند 12: عشرة تقارير قائمة على الأقل");
        definitions.Select(d => d.Key).Should().OnlyHaveUniqueItems("مفاتيح التقارير مثبّتة ولا تتكرر");
        definitions.Should().OnlyContain(d =>
                !string.IsNullOrWhiteSpace(d.RequiredPermission),
            "كل تقرير يصرّح بصلاحية بنائه — لا تقرير مفتوح بلا بوابة");
    }

    [DatabaseFact]
    public async Task T16_build_metrics_match_direct_database_counts()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var reference = await SeedIncidentAsync(adminId);

        var now = DateTimeOffset.UtcNow;
        var report = await service.BuildAsync(
            adminId, "incidents_all", now.AddDays(-1), now.AddDays(1));

        // استعلام مصدر مستقل عن الخدمة نفسها — المطابقة حقيقية لا دائرة مغلقة.
        var expectedCount = await _database.DbContext.Incidents
            .CountAsync(i => !i.IsArchived
                && i.CreatedAt >= now.AddDays(-1)
                && i.CreatedAt <= now.AddDays(1));

        var totalMetric = report.Metrics.Single(m => m.LabelAr == "إجمالي الحوادث في الفترة");
        totalMetric.Value.Should().Be(expectedCount.ToString("0"),
            "أرقام التقرير = استعلام المصدر مباشرة (T-16)");

        report.Rows.Should().Contain(r => r[0] == reference,
            "الحادث المزروع يظهر ضمن جدول التقرير للفترة");
    }

    [DatabaseFact]
    public async Task T16_exported_excel_and_pdf_match_built_source()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var reference = await SeedIncidentAsync(adminId);

        var now = DateTimeOffset.UtcNow;
        var report = await service.BuildAsync(
            adminId, "incidents_all", now.AddDays(-1), now.AddDays(1));
        report.Rows.Should().NotBeEmpty("يوجد حادث على الأقل في الفترة");

        var directory = Path.Combine(
            Path.GetTempPath(), $"ecdms-t16-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        try
        {
            var excelPath = Path.Combine(directory, "report.xlsx");
            var pdfPath = Path.Combine(directory, "report.pdf");

            var excelResult = await service.ExportExcelAsync(adminId, report, excelPath);
            var pdfResult = await service.ExportPdfAsync(adminId, report, pdfPath);

            excelResult.SizeBytes.Should().BeGreaterThan(0, "ملف Excel غير فارغ");
            pdfResult.SizeBytes.Should().BeGreaterThan(1_000, "ملف PDF غير فارغ وله محتوى");

            // ── Excel: كل خلية مطابقة لحالة البناء نفسها ──
            using (var workbook = new XLWorkbook(excelPath))
            {
                var sheet = workbook.Worksheet(1);

                var headerRow = FindHeaderRow(sheet, report.ColumnHeaders);
                headerRow.Should().BePositive("ترويسة الجدول محفوظة في الملف كما في البناء");

                for (var i = 0; i < report.Rows.Count; i++)
                {
                    for (var c = 0; c < report.ColumnHeaders.Count; c++)
                    {
                        sheet.Cell(headerRow + 1 + i, c + 1).GetString()
                            .Should().Be(report.Rows[i][c],
                                $"خلية الصف {i + 1} العمود {c + 1} من نفس استعلام المصدر");
                    }
                }

                // مؤشر واحد على الأقل مكتوب في كتلة المؤشرات بنفس قيمته.
                var metric = report.Metrics.First(m => m.LabelAr == "إجمالي الحوادث في الفترة");
                var metricRow = FindMetricValueRow(sheet, metric.LabelAr, headerRow);
                metricRow.Should().BePositive("كتلة المؤشرات محفوظة في الملف");
                sheet.Cell(metricRow, 2).GetString().Should().Be(metric.Value,
                    "قيمة المؤشر في Excel = قيمته في الكيان المبني");
            }

            // ── PDF: نصه يحمل رقم المصدر نفسه (لا اختراع أرقام) ──
            using (var pdf = PdfDocument.Open(pdfPath))
            {
                var text = string.Concat(pdf.GetPages().Select(p => p.Text));
                text.Should().NotBeNullOrEmpty("الملف يحتوي نصاً قابلاً للاستخراج");
                text.Trim().Should().NotBeEmpty("الملف يحتوي نصاً قابلاً للاستخراج");
                text.Should().Contain(reference,
                    "جدول PDF من نفس استعلام المصدر: رقم الحادث يظهر في نص الملف (T-16)");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // تنظيف اختياري لملف مؤقت — لا يُسقط الاختبار بعد نجاحه.
            }
        }
    }

    [DatabaseFact]
    public async Task T16_build_rejects_unknown_report_and_inverted_period()
    {
        var service = CreateService();
        var adminId = await AdminIdAsync();
        var now = DateTimeOffset.UtcNow;

        var unknown = async () => await service.BuildAsync(
            adminId, "not_a_report", now.AddDays(-1), now.AddDays(1));
        (await unknown.Should().ThrowAsync<DomainException>())
            .WithMessage("*تقرير غير معروف*");

        var inverted = async () => await service.BuildAsync(
            adminId, "incidents_all", now, now.AddDays(-1));
        (await inverted.Should().ThrowAsync<DomainException>())
            .WithMessage("*تتجاوز نهايتها*");
    }

    [DatabaseFact]
    public async Task T16_build_rejects_user_without_report_permission()
    {
        var service = CreateService();
        var viewerId = await CreateViewerAsync();
        var now = DateTimeOffset.UtcNow;

        // viewer يملك report_gen.view (عرض الكتالوج) لكنه بلا incident.view
        // — بناء تقرير الحوادث يجب أن يُرفض برفض صلاحيات صريح لا بجدول فارغ.
        var definitions = await service.ListDefinitionsAsync(viewerId);
        definitions.Should().NotBeEmpty("الكتالوج نفسه متاح لمن يملك report_gen.view");

        var blocked = async () => await service.BuildAsync(
            viewerId, "incidents_all", now.AddDays(-1), now.AddDays(1));
        (await blocked.Should().ThrowAsync<ForbiddenException>())
            .WithMessage("*incident.view*",
                "غياب صلاحية التقرير يُرفض برفض معلن يذكر الكود (A6) لا بجدول فارغ");
    }

    private static int FindHeaderRow(IXLWorksheet sheet, IReadOnlyList<string> headers)
    {
        for (var row = 1; row <= 80; row++)
        {
            var matches = true;
            for (var c = 0; c < headers.Count; c++)
            {
                if (!string.Equals(sheet.Cell(row, c + 1).GetString(), headers[c], StringComparison.Ordinal))
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                return row;
            }
        }

        return -1;
    }

    private static int FindMetricValueRow(IXLWorksheet sheet, string label, int beforeRow)
    {
        var limit = beforeRow > 0 ? beforeRow : 40;
        for (var row = 1; row < limit; row++)
        {
            if (string.Equals(sheet.Cell(row, 1).GetString(), label, StringComparison.Ordinal))
            {
                return row;
            }
        }

        return -1;
    }
}
