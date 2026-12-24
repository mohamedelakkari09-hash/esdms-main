using System.Globalization;
using ClosedXML.Excel;
using ECDMS.Application.Dashboard;
using ECDMS.Application.Identity;
using ECDMS.Application.Reports;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Reports;

/// <summary>
/// مركز التقارير (D-08): كتالوج 11 تقريراً قائماً (لا مصمم مرئي) — كل تقرير
/// باستعلام حيّ على PostgreSQL للفترة المحددة، والتصديران PDF وExcel يأكلان
/// **الكيان المبني نفسه** فلا تختلف أرقام الملف عن المعاينة (T-16).
/// الترخيص: QuestPDF برخصة Community (شرطها استيفاؤه موثّقاً في docs/phase-5)
/// + ClosedXML برخصة MIT — الإصداران والترخيصان مثبتان في Directory.Packages.props.
/// الترويسة تحمل تاريخ الإنشاء والمصدر والمعدّ ومستوى الاعتماد (02 بند 12).
/// </summary>
public sealed class ReportGenerationService : IReportGenerationService
{
    private static readonly ReportDefinition[] Catalog =
    [
        new("reports_incoming", "البلاغات الواردة",
            "البلاغات الواردة خلال الفترة حسب حالتها وقنوات استقبالها.", "report.view_all"),
        new("incidents_all", "الحوادث المسجَّلة",
            "حوادث أُنشئت خلال الفترة بحالتها وخطورتها.", "incident.view"),
        new("incidents_active", "الحوادث النشطة",
            "الحالات غير المغلقة وقت توليد التقرير.", "incident.view"),
        new("risk_assessments", "تقييمات المخاطر",
            "تقييمات المخاطر خلال الفترة بدرجاتها الآلية واليدوية وحالة اعتمادها.", "incident.view"),
        new("damages_costs", "الأضرار والتقديرات المالية",
            "أضرار خلال الفترة بتقديراتها الأولية والنهائية وحالة إصلاحها.", "incident.view"),
        new("tasks_status", "المهام والتكليفات",
            "مهام أُنشئت خلال الفترة بحالاتها وأولوياتها واستحقاقاتها.", "team.view"),
        new("teams_availability", "الفرق والتوافر",
            "حالة الفرق وأعداد أعضائها وقت توليد التقرير.", "team.view"),
        new("services_outages", "انقطاعات الخدمات",
            "انقطاعات الخدمات البلدية خلال الفترة بأوقات الاستعادة.", "service.view"),
        new("coordination_requests", "طلبات التنسيق مع الجهات",
            "طلبات الدعم الخارجية خلال الفترة بحالاتها وردودها.", "liaison.view"),
        new("response_times", "زمن الاستجابة",
            "فارق التسجيل وبدء الاستجابة لحوادث الفترة.", "incident.view"),
        new("dashboard_indicators", "ملخص مؤشرات لوحة القيادة",
            "نفس مؤشرات لوحة القيادة لحظة توليد التقرير (الأجزاء غير المتاحة تظهر بسببها).",
            "report_gen.view"),
        new("municipal_emergency_inventory", "حالة مخزون البلدية للطوارئ",
            "حالة جميع الموارد البلدية مع كمياتها وتوافرها وحالة التآكل والغرض (متعدد الأغراض/مخصص للكوارث) وقسم الملكية.",
            "report_gen.view"),
    ];

    private static readonly ReportVerificationStatus[] PendingReportStatuses =
    [
        ReportVerificationStatus.Received,
        ReportVerificationStatus.UnderReview,
        ReportVerificationStatus.NeedMoreInfo,
    ];

    private static readonly TaskStatus[] OpenTaskStatuses =
    [
        TaskStatus.New,
        TaskStatus.Assigned,
        TaskStatus.InProgress,
        TaskStatus.OnHold,
        TaskStatus.WaitingExternal,
    ];

    private static readonly object LicenseGate = new();
    private static volatile bool _licenseConfigured;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IDashboardService _dashboard;

    public ReportGenerationService(
        EcdmsDbContext dbContext,
        IPermissionService permissions,
        IDashboardService dashboard)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _dashboard = dashboard ?? throw new ArgumentNullException(nameof(dashboard));
    }

    public async Task<IReadOnlyList<ReportDefinition>> ListDefinitionsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report_gen.view", cancellationToken);
        return Catalog;
    }

    public async Task<GeneratedReport> BuildAsync(
        Guid actorUserId,
        string reportKey,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report_gen.view", cancellationToken);

        if (from > until)
        {
            throw new DomainException("بداية الفترة تتجاوز نهايتها — اختر فترة صحيحة.");
        }

        var definition = Catalog.FirstOrDefault(d =>
                string.Equals(d.Key, reportKey?.Trim(), StringComparison.Ordinal))
            ?? throw new DomainException($"تقرير غير معروف: «{reportKey}».");

        // صلاحية التقرير نفسه (بيانات أوسع من report_gen.view) — رفض مدوَّن في التدقيق.
        await _permissions.EnsureAsync(actorUserId, definition.RequiredPermission, cancellationToken);

        var preparedBy = await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken)
            ?? "غير معروف";

        var body = definition.Key switch
        {
            "reports_incoming" => await BuildReportsIncomingAsync(from, until, cancellationToken),
            "incidents_all" => await BuildIncidentsAllAsync(from, until, cancellationToken),
            "incidents_active" => await BuildIncidentsActiveAsync(cancellationToken),
            "risk_assessments" => await BuildRiskAssessmentsAsync(from, until, cancellationToken),
            "damages_costs" => await BuildDamagesCostsAsync(from, until, cancellationToken),
            "tasks_status" => await BuildTasksStatusAsync(from, until, cancellationToken),
            "teams_availability" => await BuildTeamsAvailabilityAsync(cancellationToken),
            "services_outages" => await BuildServicesOutagesAsync(from, until, cancellationToken),
            "coordination_requests" => await BuildCoordinationRequestsAsync(from, until, cancellationToken),
            "response_times" => await BuildResponseTimesAsync(from, until, cancellationToken),
            "dashboard_indicators" => await BuildDashboardIndicatorsAsync(actorUserId, cancellationToken),
            "municipal_emergency_inventory" => await BuildMunicipalEmergencyInventoryAsync(cancellationToken),
            _ => throw new DomainException($"منفّذ التقرير «{reportKey}» غير مكتمل."),
        };

        return new GeneratedReport(
            definition.Key,
            definition.TitleAr,
            definition.DescriptionAr,
            from,
            until,
            preparedBy,
            DateTimeOffset.UtcNow,
            body.Metrics,
            body.ColumnHeaders,
            body.Rows);
    }

    public async Task<ExportResult> ExportPdfAsync(
        Guid actorUserId,
        GeneratedReport report,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        await _permissions.EnsureAsync(actorUserId, "report_gen.export", cancellationToken);

        EnsureOutputDirectory(filePath);
        EnsureQuestPdfLicense();
        QuestPdfDocument(report).GeneratePdf(filePath);

        return ToResult(filePath, "PDF");
    }

    public async Task<ExportResult> ExportExcelAsync(
        Guid actorUserId,
        GeneratedReport report,
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        await _permissions.EnsureAsync(actorUserId, "report_gen.export", cancellationToken);

        EnsureOutputDirectory(filePath);
        WriteExcel(report, filePath);

        return ToResult(filePath, "Excel");
    }

    // ───────────────────────── بانات التقارير (استعلامات حيّة) ─────────────────────────

    private sealed record ReportBody(
        IReadOnlyList<ReportMetric> Metrics,
        IReadOnlyList<string> ColumnHeaders,
        IReadOnlyList<IReadOnlyList<string>> Rows);

    private static ReportBody Body(
        IReadOnlyList<ReportMetric> metrics,
        IReadOnlyList<string> headers,
        IReadOnlyList<string[]> rows)
        => new(metrics, headers, rows);

    private async Task<ReportBody> BuildReportsIncomingAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var reports = await _dbContext.Reports
            .AsNoTracking()
            .Where(r => r.ReceivedAt >= from && r.ReceivedAt <= to)
            .OrderByDescending(r => r.ReceivedAt)
            .Select(r => new
            {
                r.ReferenceNo,
                r.ReceivedAt,
                r.Channel,
                r.VerificationStatus,
                TypeName = r.IncidentType != null ? r.IncidentType.NameAr : "—",
            })
            .ToListAsync(cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("إجمالي البلاغات في الفترة", reports.Count.ToString("0")),
            new("بانتظار التحقق", reports.Count(r => PendingReportStatuses.Contains(r.VerificationStatus)).ToString("0")),
            new("متحقق منها", reports.Count(r => r.VerificationStatus == ReportVerificationStatus.Verified).ToString("0")),
            new("مرفوضة", reports.Count(r => r.VerificationStatus == ReportVerificationStatus.Rejected).ToString("0")),
        };

        var rows = reports
            .Select(r => new[]
            {
                r.ReferenceNo,
                r.ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                r.Channel,
                ReportLabels.Of(r.VerificationStatus),
                r.TypeName,
            })
            .ToList();

        return Body(metrics, ["الرقم", "وقت الاستلام", "القناة", "حالة التحقق", "النوع"], rows);
    }

    private async Task<ReportBody> BuildIncidentsAllAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var incidents = await _dbContext.Incidents
            .AsNoTracking()
            .Where(i => !i.IsArchived && i.CreatedAt >= from && i.CreatedAt <= to)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new
            {
                i.ReferenceNo,
                i.Title,
                i.Status,
                i.Severity,
                i.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("إجمالي الحوادث في الفترة", incidents.Count.ToString("0")),
            new("منها نشطة الآن", incidents.Count(i => i.Status != IncidentStatus.Closed).ToString("0")),
            new("مغلقة", incidents.Count(i => i.Status == IncidentStatus.Closed).ToString("0")),
            new("حرجة/عاجلة", incidents.Count(i =>
                i.Severity == SeverityLevel.Critical || i.Severity == SeverityLevel.High).ToString("0")),
        };

        var rows = incidents
            .Select(i => new[]
            {
                i.ReferenceNo,
                i.Title,
                ReportLabels.Of(i.Status),
                ReportLabels.Of(i.Severity),
                i.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            })
            .ToList();

        return Body(metrics, ["الرقم", "العنوان", "الحالة", "الخطورة", "أُنشئ"], rows);
    }

    private async Task<ReportBody> BuildIncidentsActiveAsync(CancellationToken cancellationToken)
    {
        var incidents = await _dbContext.Incidents
            .AsNoTracking()
            .Where(i => !i.IsArchived && i.Status != IncidentStatus.Closed)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new
            {
                i.ReferenceNo,
                i.Title,
                i.Status,
                i.Severity,
                i.CreatedAt,
                i.ResponseStartedAt,
            })
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var metrics = new List<ReportMetric>
        {
            new("حوادث نشطة وقت التوليد", incidents.Count.ToString("0")),
            new("حرجة/عاجلة", incidents.Count(i =>
                i.Severity == SeverityLevel.Critical || i.Severity == SeverityLevel.High).ToString("0")),
            new("باستجابة مسجَّلة", incidents.Count(i => i.ResponseStartedAt != null).ToString("0")),
            new("متوسط العمر (أيام)",
                (incidents.Count == 0
                    ? 0
                    : Math.Round(incidents.Average(i => (now - i.CreatedAt).TotalDays), 1))
                .ToString("0.0", CultureInfo.InvariantCulture)),
        };

        var rows = incidents
            .Select(i => new[]
            {
                i.ReferenceNo,
                i.Title,
                ReportLabels.Of(i.Status),
                ReportLabels.Of(i.Severity),
                i.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            })
            .ToList();

        return Body(metrics, ["الرقم", "العنوان", "الحالة", "الخطورة", "أُنشئ"], rows);
    }

    private async Task<ReportBody> BuildRiskAssessmentsAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var assessments = await _dbContext.RiskAssessments
            .AsNoTracking()
            .Where(a => a.AssessedAt >= from && a.AssessedAt <= to)
            .OrderByDescending(a => a.AssessedAt)
            .Select(a => new
            {
                IncidentRef = a.Incident.ReferenceNo,
                a.Kind,
                a.AutoScore,
                a.ManualScore,
                a.ApprovedBy,
                a.IsStale,
                a.AssessedAt,
            })
            .ToListAsync(cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("عدد التقييمات في الفترة", assessments.Count.ToString("0")),
            new("متوسط الدرجة الفعّالة", assessments.Count == 0
                ? "0"
                : Math.Round(assessments.Average(a => (double)(a.ManualScore ?? a.AutoScore)), 1)
                    .ToString("0.0", CultureInfo.InvariantCulture)),
            new("بانتظار اعتماد", assessments.Count(a => a.ApprovedBy == null).ToString("0")),
            new("بائدة (سبقها تقييم أحدث)", assessments.Count(a => a.IsStale).ToString("0")),
        };

        var rows = assessments
            .Select(a => new[]
            {
                a.IncidentRef,
                ReportLabels.OfRiskKind(a.Kind),
                a.AutoScore.ToString("0"),
                a.ManualScore?.ToString("0") ?? "—",
                (a.ManualScore ?? a.AutoScore).ToString("0"),
                a.AssessedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
            })
            .ToList();

        return Body(
            metrics,
            ["الحادث", "النوع", "الدرجة الآلية", "الدرجة اليدوية", "الفعّالة", "وقت التقييم"],
            rows);
    }

    private async Task<ReportBody> BuildDamagesCostsAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var damages = await _dbContext.DamageAssessments
            .AsNoTracking()
            .Where(d => !d.IsArchived && d.CreatedAt >= from && d.CreatedAt <= to)
            .OrderBy(d => d.ReferenceNo)
            .Select(d => new
            {
                d.ReferenceNo,
                IncidentRef = d.Incident.ReferenceNo,
                d.DamageType,
                d.Severity,
                d.EstInitialCost,
                d.EstFinalCost,
                d.RemediationStatus,
                d.IsCostApproved,
            })
            .ToListAsync(cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("عدد الأضرار في الفترة", damages.Count.ToString("0")),
            new("مجموع التقدير الأولي",
                damages.Sum(d => d.EstInitialCost ?? 0m).ToString("N0", CultureInfo.InvariantCulture)),
            new("مجموع التقدير النهائي",
                damages.Sum(d => d.EstFinalCost ?? 0m).ToString("N0", CultureInfo.InvariantCulture)),
            new("قيد المعالجة", damages.Count(d =>
                d.RemediationStatus != DamageRemediationStatus.Completed).ToString("0")),
            new("بتكلفة معتمدة", damages.Count(d => d.IsCostApproved).ToString("0")),
        };

        var rows = damages
            .Select(d => new[]
            {
                d.ReferenceNo,
                d.IncidentRef,
                d.DamageType,
                ReportLabels.Of(d.Severity),
                d.EstInitialCost?.ToString("N0", CultureInfo.InvariantCulture) ?? "—",
                d.EstFinalCost?.ToString("N0", CultureInfo.InvariantCulture) ?? "—",
                ReportLabels.Of(d.RemediationStatus),
            })
            .ToList();

        return Body(
            metrics,
            ["الرقم", "الحادث", "النوع", "الخطورة", "أولي", "نهائي", "الإصلاح"],
            rows);
    }

    private async Task<ReportBody> BuildTasksStatusAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var tasks = await _dbContext.Tasks
            .AsNoTracking()
            .Where(t => !t.IsArchived && t.CreatedAt >= from && t.CreatedAt <= to)
            .OrderBy(t => t.ReferenceNo)
            .Select(t => new
            {
                t.ReferenceNo,
                t.Title,
                t.Status,
                t.Priority,
                t.DueAt,
                TeamName = t.Team != null ? t.Team.NameAr : "—",
            })
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var metrics = new List<ReportMetric>
        {
            new("مهام أُنشئت في الفترة", tasks.Count.ToString("0")),
            new("منجزة", tasks.Count(t => t.Status == TaskStatus.Completed).ToString("0")),
            new("قيد التنفيذ", tasks.Count(t => t.Status == TaskStatus.InProgress).ToString("0")),
            new("متأخرة الآن من هذه المهام", tasks.Count(t =>
                t.DueAt != null
                && t.DueAt < now
                && OpenTaskStatuses.Contains(t.Status)).ToString("0")),
        };

        var rows = tasks
            .Select(t => new[]
            {
                t.ReferenceNo,
                t.Title,
                ReportLabels.Of(t.Status),
                ReportLabels.Of(t.Priority),
                t.DueAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "—",
                t.TeamName,
            })
            .ToList();

        return Body(
            metrics,
            ["الرقم", "العنوان", "الحالة", "الأولوية", "الاستحقاق", "الفريق"],
            rows);
    }

    private async Task<ReportBody> BuildTeamsAvailabilityAsync(CancellationToken cancellationToken)
    {
        var teams = await _dbContext.Teams
            .AsNoTracking()
            .Where(t => !t.IsArchived)
            .OrderBy(t => t.Code)
            .Select(t => new
            {
                t.Id,
                t.Code,
                t.NameAr,
                t.Specialty,
                t.Status,
            })
            .ToListAsync(cancellationToken);

        // عدّاد الأعضاء استعلام واحد (لا N+1 لكل صف).
        var memberCounts = await _dbContext.TeamMembers
            .AsNoTracking()
            .GroupBy(m => m.TeamId)
            .Select(g => new { TeamId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.TeamId, g => g.Count, cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("عدد الفرق", teams.Count.ToString("0")),
            new("متاحة", teams.Count(t => t.Status == TeamStatus.Available).ToString("0")),
            new("خارج الخدمة", teams.Count(t => t.Status == TeamStatus.OffDuty).ToString("0")),
            new("إجمالي الأعضاء", memberCounts.Values.Sum().ToString("0")),
        };

        var rows = teams
            .Select(t => new[]
            {
                t.Code,
                t.NameAr,
                string.IsNullOrWhiteSpace(t.Specialty) ? "—" : t.Specialty!,
                ReportLabels.Of(t.Status),
                (memberCounts.TryGetValue(t.Id, out var count) ? count : 0).ToString("0"),
            })
            .ToList();

        return Body(metrics, ["الكود", "الاسم", "التخصص", "الإتاحة", "الأعضاء"], rows);
    }

    private async Task<ReportBody> BuildMunicipalEmergencyInventoryAsync(CancellationToken cancellationToken)
    {
        var resources = await _dbContext.Resources
            .AsNoTracking()
            .Where(r => !r.IsArchived)
            .OrderBy(r => r.Code)
            .Select(r => new
            {
                r.Code,
                r.NameAr,
                r.Kind,
                r.QuantityTotal,
                r.QuantityAvailable,
                r.WearCondition,
                r.IsDedicatedToDisaster,
                r.OwningDepartment,
                r.AcquisitionDate,
                r.UsefulLifeYears,
            })
            .ToListAsync(cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("إجمالي الموارد", resources.Count.ToString("0")),
            new("مخصص للكوارث", resources.Count(r => r.IsDedicatedToDisaster).ToString("0")),
            new("متعدد الأغراض", resources.Count(r => !r.IsDedicatedToDisaster).ToString("0")),
            new("إجمالي الكمية", resources.Sum(r => r.QuantityTotal).ToString("0")),
            new("المتاح", resources.Sum(r => r.QuantityAvailable).ToString("0")),
            new("يحتاج صيانة/استبدال", resources.Count(r => r.WearCondition is ResourceLifeCycleCondition.Poor or ResourceLifeCycleCondition.OutOfService).ToString("0")),
        };

        var rows = resources
            .Select(r => new[]
            {
                r.Code,
                r.NameAr,
                r.Kind.ToString(),
                r.QuantityTotal.ToString("0"),
                r.QuantityAvailable.ToString("0"),
                r.WearCondition.ToString(),
                r.IsDedicatedToDisaster ? "نعم" : "لا",
                string.IsNullOrWhiteSpace(r.OwningDepartment) ? "—" : r.OwningDepartment!,
                r.AcquisitionDate?.ToString("yyyy-MM-dd") ?? "—",
                r.UsefulLifeYears?.ToString("0") ?? "—",
            })
            .ToList();

        return Body(metrics, ["الكود", "الاسم", "النوع", "الإجمالي", "المتاح", "حالة التآكل", "مخصص للكوارث", "القسم المالك", "تاريخ الاقتناء", "العمر الافتراضي (سنة)"], rows);
    }

    private async Task<ReportBody> BuildServicesOutagesAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var outages = await _dbContext.ServiceDisruptions
            .AsNoTracking()
            .Where(d => d.OutageStart >= from && d.OutageStart <= to)
            .OrderByDescending(d => d.OutageStart)
            .Select(d => new
            {
                ServiceName = d.Service.NameAr,
                IncidentRef = d.Incident.ReferenceNo,
                d.ImpactScope,
                d.OutageStart,
                d.RestoredAt,
                d.Status,
            })
            .ToListAsync(cancellationToken);

        var restoredDurations = outages
            .Where(o => o.RestoredAt != null)
            .Select(o => (o.RestoredAt!.Value - o.OutageStart).TotalHours)
            .ToList();

        var metrics = new List<ReportMetric>
        {
            new("انقطاعات في الفترة", outages.Count.ToString("0")),
            new("نشطة (لم تُستعد)", outages.Count(o => o.Status == ServiceDisruptionStatus.Active).ToString("0")),
            new("مستعادة", outages.Count(o => o.Status == ServiceDisruptionStatus.Restored).ToString("0")),
            new("متوسط زمن الاستعادة (ساعة)", restoredDurations.Count == 0
                ? "—"
                : Math.Round(restoredDurations.Average(), 1).ToString("0.0", CultureInfo.InvariantCulture)),
        };

        var rows = outages
            .Select(o => new[]
            {
                o.ServiceName,
                o.IncidentRef,
                string.IsNullOrWhiteSpace(o.ImpactScope) ? "—" : o.ImpactScope!,
                o.OutageStart.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                o.RestoredAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "—",
                ReportLabels.Of(o.Status),
            })
            .ToList();

        return Body(
            metrics,
            ["الخدمة", "الحادث", "النطاق", "بدا الانقطاع", "استُعيدت", "الحالة"],
            rows);
    }

    private async Task<ReportBody> BuildCoordinationRequestsAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var requests = await _dbContext.CoordinationRequests
            .AsNoTracking()
            .Where(c => !c.IsArchived && c.CreatedAt >= from && c.CreatedAt <= to)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.ReferenceNo,
                OrgName = c.Org.NameAr,
                IncidentRef = c.Incident.ReferenceNo,
                c.Status,
                c.ReferredAt,
                c.RespondedAt,
            })
            .ToListAsync(cancellationToken);

        var metrics = new List<ReportMetric>
        {
            new("طلبات في الفترة", requests.Count.ToString("0")),
            new("مفتوحة (مُحرَّر/جارٍ)", requests.Count(c =>
                c.Status == CoordinationStatus.Requested || c.Status == CoordinationStatus.Ongoing).ToString("0")),
            new("مُستلَمة", requests.Count(c => c.Status == CoordinationStatus.Received).ToString("0")),
            new("مغلقة", requests.Count(c => c.Status == CoordinationStatus.Closed).ToString("0")),
        };

        var rows = requests
            .Select(c => new[]
            {
                c.ReferenceNo,
                c.OrgName,
                c.IncidentRef,
                ReportLabels.Of(c.Status),
                c.ReferredAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                c.RespondedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "—",
            })
            .ToList();

        return Body(
            metrics,
            ["الرقم", "الجهة", "الحادث", "الحالة", "أُحيل", "الرد"],
            rows);
    }

    private async Task<ReportBody> BuildResponseTimesAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var incidents = await _dbContext.Incidents
            .AsNoTracking()
            .Where(i => !i.IsArchived && i.CreatedAt >= from && i.CreatedAt <= to)
            .Select(i => new
            {
                i.ReferenceNo,
                i.Title,
                i.CreatedAt,
                i.ResponseStartedAt,
            })
            .ToListAsync(cancellationToken);

        var responded = incidents
            .Where(i => i.ResponseStartedAt != null)
            .Select(i => new
            {
                i.ReferenceNo,
                i.Title,
                i.CreatedAt,
                ResponseStartedAt = i.ResponseStartedAt!.Value,
                Minutes = Math.Round((i.ResponseStartedAt.Value - i.CreatedAt).TotalMinutes, 1),
            })
            .OrderBy(i => i.Minutes)
            .ToList();

        var metrics = new List<ReportMetric>
        {
            new("حوادث الفترة", incidents.Count.ToString("0")),
            new("باستجابة مسجَّلة", responded.Count.ToString("0")),
            new("متوسط زمن الاستجابة (دقيقة)", responded.Count == 0
                ? "—"
                : Math.Round(responded.Average(r => r.Minutes), 1).ToString("0.0", CultureInfo.InvariantCulture)),
            new("أطول استجابة (دقيقة)", responded.Count == 0
                ? "—"
                : responded.Max(r => r.Minutes).ToString("0.0", CultureInfo.InvariantCulture)),
        };

        var rows = responded
            .Select(i => new[]
            {
                i.ReferenceNo,
                i.Title,
                i.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                i.ResponseStartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                i.Minutes.ToString("0.0", CultureInfo.InvariantCulture),
            })
            .ToList();

        return Body(
            metrics,
            ["الرقم", "العنوان", "أُنشئ", "بدأ الاستجابة", "الفارق (دقيقة)"],
            rows);
    }

    private async Task<ReportBody> BuildDashboardIndicatorsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var snapshot = await _dashboard.GetSnapshotAsync(actorUserId, cancellationToken);

        var metrics = snapshot.Indicators
            .Where(t => t.IsAvailable)
            .Select(t => new ReportMetric(t.TitleAr, t.Value))
            .ToList();

        var rows = snapshot.Indicators
            .Select(t => new[]
            {
                t.TitleAr,
                t.IsAvailable ? t.Value : "—",
                t.Hint,
            })
            .ToList();

        return Body(metrics, ["المؤشر", "القيمة", "الملاحظة"], rows);
    }

    // ───────────────────────── تصدير PDF (QuestPDF) ─────────────────────────

    private static void EnsureQuestPdfLicense()
    {
        if (_licenseConfigured)
        {
            return;
        }

        lock (LicenseGate)
        {
            if (_licenseConfigured)
            {
                return;
            }

            // رخصة Community المجانية — شرط الاستيفاء موثّق في docs/phase-5 وD-08.
            QuestPDF.Settings.License = LicenseType.Community;
            _licenseConfigured = true;
        }
    }

    /// <summary>
    /// خط عربي للـPDF: مسارات مرشّحة من نظام التشغيل (Segoe UI على Windows حسب D-06)
    /// مع احتياطات Noto/DejaVu على Linux؛ لا وجود لخط بديل فالـPDF يُبنى بالخط
    /// المضمَّن Lato (يتراجع لاتينياً) — البيئة الحقيقية للتسليم Windows.
    /// </summary>
    private static readonly Lazy<string?> ArabicFontFamily =
        new(LocateArabicFont, LazyThreadSafetyMode.ExecutionAndPublication);

    private static string? LocateArabicFont()
    {
        var windowsFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        (string Path, string Family)[] candidates =
        [
            (Path.Combine(windowsFonts, "segoeui.ttf"), "Segoe UI"),
            (Path.Combine(windowsFonts, "arial.ttf"), "Arial"),
            ("/usr/share/fonts/truetype/noto/NotoKufiArabic-Regular.ttf", "Noto Kufi Arabic"),
            ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "DejaVu Sans"),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".fonts/NotoKufiArabic-Regular.ttf"), "Noto Kufi Arabic"),
        ];

        foreach (var (path, family) in candidates)
        {
            if (!File.Exists(path))
            {
                continue;
            }

            try
            {
                QuestPDF.Drawing.FontManager.RegisterFontFromFile(path);
                return family;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // ملف خط تالف/ممنوع في هذه البيئة — جرّب المرشّح التالي (لا يُسقط التصدير).
            }
        }

        return null;
    }

    private static Document QuestPdfDocument(GeneratedReport report)
    {
        var family = ArabicFontFamily.Value;

        return Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.5f, Unit.Centimetre);
                page.DefaultTextStyle(style =>
                {
                    var sized = style.FontSize(10);
                    return family is null ? sized : sized.FontFamily(family);
                });

                page.Header().Column(header =>
                {
                    header.Spacing(3);
                    header.Item().AlignRight().Text(report.TitleAr).FontSize(17).Bold();
                    header.Item().AlignRight().Text(report.DescriptionAr).FontSize(9.5f)
                        .FontColor("#4B5563");
                    header.Item().PaddingTop(4).BorderBottom(1).BorderColor("#1F3A5F")
                        .PaddingBottom(4).Row(line =>
                        {
                            line.RelativeItem().AlignRight()
                                .Text($"الفترة: {report.From:yyyy-MM-dd} — {report.To:yyyy-MM-dd}")
                                .FontSize(9);
                            line.RelativeItem().AlignLeft()
                                .Text($"وقت التوليد: {report.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm}")
                                .FontSize(9);
                        });
                    header.Item().Text(
                            $"المصدر: قاعدة بيانات ECDMS (استعلام مباشر وقت الإنشاء) • "
                            + $"المعدّ: {report.PreparedBy} • مستوى الاعتماد: تقرير آلي غير معتمد")
                        .FontSize(8.5f)
                        .FontColor("#6B7280");
                });

                page.Content().ContentFromRightToLeft().PaddingTop(12).Column(content =>
                {
                    content.Spacing(10);

                    if (report.Metrics.Count > 0)
                    {
                        content.Item().Background("#EEF2F7").Padding(8).Column(metrics =>
                        {
                            metrics.Spacing(3);
                            metrics.Item().Text("المؤشرات").Bold().FontSize(12);
                            foreach (var metric in report.Metrics)
                            {
                                metrics.Item().Row(line =>
                                {
                                    line.RelativeItem().AlignRight().Text(metric.LabelAr).FontSize(9.5f);
                                    line.ConstantItem(120).AlignLeft().Text(metric.Value).Bold().FontSize(9.5f);
                                });
                            }
                        });
                    }

                    if (report.Rows.Count == 0)
                    {
                        content.Item().Text("لا توجد سجلات في الفترة المحددة.")
                            .FontColor("#6B7280");
                        return;
                    }

                    content.Item().Table(table =>
                    {
                        var columnCount = report.ColumnHeaders.Count;
                        table.ColumnsDefinition(columns =>
                        {
                            for (var i = 0; i < columnCount; i++)
                            {
                                columns.RelativeColumn();
                            }
                        });

                        // رأس مُعلَّم في Header يُعاد في كل صفحة (تقارير طويلة). 
                        table.Header(header =>
                        {
                            foreach (var headerText in report.ColumnHeaders)
                            {
                                header.Cell().Background("#1F3A5F").Padding(4)
                                    .Text(headerText).FontColor("#FFFFFF").Bold().FontSize(9);
                            }
                        });

                        var rowIndex = 0;
                        foreach (var dataRow in report.Rows)
                        {
                            var background = rowIndex % 2 == 0 ? "#FFFFFF" : "#F3F6FA";
                            foreach (var cell in dataRow)
                            {
                                table.Cell().Background(background)
                                    .BorderBottom(0.5f).BorderColor("#D7DEE8")
                                    .Padding(4).Text(cell).FontSize(9);
                            }

                            rowIndex++;
                        }
                    });
                });

                page.Footer().AlignCenter().Text(footer =>
                {
                    footer.Span("صفحة ").FontSize(9);
                    footer.CurrentPageNumber().FontSize(9);
                    footer.Span(" من ").FontSize(9);
                    footer.TotalPages().FontSize(9);
                });
            });
        });
    }

    // ───────────────────────── تصدير Excel (ClosedXML) ─────────────────────────

    private static void WriteExcel(GeneratedReport report, string filePath)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("التقرير");

        var row = 1;
        sheet.Cell(row, 1).Value = report.TitleAr;
        sheet.Cell(row, 1).Style.Font.SetBold();
        sheet.Cell(row, 1).Style.Font.SetFontSize(14);
        row++;
        sheet.Cell(row, 1).Value = report.DescriptionAr;
        row++;
        sheet.Cell(row, 1).Value =
            $"الفترة: {report.From:yyyy-MM-dd} — {report.To:yyyy-MM-dd}";
        row++;
        sheet.Cell(row, 1).Value =
            $"المصدر: قاعدة بيانات ECDMS (استعلام مباشر) • المعدّ: {report.PreparedBy}";
        row++;
        sheet.Cell(row, 1).Value =
            $"وقت التوليد: {report.GeneratedAt.ToLocalTime():yyyy-MM-dd HH:mm} "
            + "• مستوى الاعتماد: تقرير آلي غير معتمد";
        row += 2;

        sheet.Cell(row, 1).Value = "المؤشرات";
        sheet.Cell(row, 1).Style.Font.SetBold();
        row++;
        foreach (var metric in report.Metrics)
        {
            sheet.Cell(row, 1).Value = metric.LabelAr;
            sheet.Cell(row, 2).Value = metric.Value;
            row++;
        }

        row++;
        var headerRow = row;
        for (var c = 0; c < report.ColumnHeaders.Count; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = report.ColumnHeaders[c];
            cell.Style.Font.SetBold();
            cell.Style.Font.SetFontColor(XLColor.White);
            cell.Style.Fill.SetBackgroundColor(XLColor.FromArgb(31, 58, 95));
        }

        row++;
        foreach (var dataRow in report.Rows)
        {
            for (var c = 0; c < dataRow.Count; c++)
            {
                sheet.Cell(row, c + 1).Value = dataRow[c];
            }

            row++;
        }

        for (var c = 1; c <= report.ColumnHeaders.Count; c++)
        {
            var width = report.ColumnHeaders[c - 1].Length;
            foreach (var dataRow in report.Rows)
            {
                if (c - 1 < dataRow.Count)
                {
                    width = Math.Max(width, dataRow[c - 1].Length);
                }
            }

            sheet.Column(c).Width = Math.Clamp(width + 4, 10, 60);
        }

        workbook.SaveAs(filePath);
    }

    // ───────────────────────── أدوات مشتركة ─────────────────────────

    private static void EnsureOutputDirectory(string filePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static ExportResult ToResult(string filePath, string format)
    {
        var info = new FileInfo(filePath);
        if (!info.Exists || info.Length == 0)
        {
            throw new DomainException($"تعذّر إنشاء ملف {format} — الملف غير موجود أو فارغ.");
        }

        return new ExportResult(info.FullName, info.Length, format);
    }
}
