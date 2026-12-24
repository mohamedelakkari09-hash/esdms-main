using ECDMS.Application.Dashboard;
using ECDMS.Application.Identity;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Dashboard;

/// <summary>
/// تنفيذ لوحة القيادة: 12 مؤشراً باستعلامات مباشرة على قاعدة حقيقية وقت الفتح
/// (T-24: رقم ثابت لا يتغير = فشل). كل بلاطة تُحسب فقط إن كان المستخدم يملك
/// إحدى صلاحياتها، وإلا تظهر «غير متاح» بذكر الأكواد — لا بديل وهمي.
/// آخر البلاغات والحوادث وزمن الاستجابة بنفس منطق التوفّر: صلاحية ثم بيانات.
/// </summary>
public sealed class DashboardService : IDashboardService
{
    private static readonly TaskStatus[] OpenTaskStatuses =
    [
        TaskStatus.New,
        TaskStatus.Assigned,
        TaskStatus.InProgress,
        TaskStatus.OnHold,
        TaskStatus.WaitingExternal,
    ];

    private static readonly ReportVerificationStatus[] PendingReportStatuses =
    [
        ReportVerificationStatus.Received,
        ReportVerificationStatus.UnderReview,
        ReportVerificationStatus.NeedMoreInfo,
    ];

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;

    public DashboardService(EcdmsDbContext dbContext, IPermissionService permissions)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    public async Task<DashboardSnapshot> GetSnapshotAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var granted = (await _permissions.GetPermissionsAsync(actorUserId, cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        bool Can(params string[] codes) => codes.Any(granted.Contains);

        var now = DateTimeOffset.UtcNow;
        var indicators = new List<IndicatorTile>(12);

        // — الحوادث (incident.view) —
        var canIncidents = Can("incident.view");
        indicators.Add(await CountAsync(
            "incidents_active",
            "حوادث نشطة",
            "حالات غير مغلقة من دورة الحياة",
            canIncidents,
            "incident.view",
            () => _dbContext.Incidents.CountAsync(
                i => !i.IsArchived && i.Status != IncidentStatus.Closed, cancellationToken)));

        indicators.Add(await CountAsync(
            "incidents_severe",
            "حوادث حرجة/عاجلة",
            "خطورة High أو Critical بين النشطة",
            canIncidents,
            "incident.view",
            () => _dbContext.Incidents.CountAsync(
                i => !i.IsArchived
                    && i.Status != IncidentStatus.Closed
                    && (i.Severity == SeverityLevel.Critical || i.Severity == SeverityLevel.High),
                cancellationToken)));

        // — البلاغات (report.view_all) —
        var canReports = Can("report.view_all");
        indicators.Add(await CountAsync(
            "reports_pending",
            "بلاغات بانتظار التحقق",
            "وارد ولم يُحسم قرار التحقق بعد",
            canReports,
            "report.view_all",
            () => _dbContext.Reports.CountAsync(
                r => PendingReportStatuses.Contains(r.VerificationStatus), cancellationToken)));

        indicators.Add(await CountAsync(
            "reports_24h",
            "بلاغات آخر 24 ساعة",
            "كل القنوات خلال اليوم الماضي",
            canReports,
            "report.view_all",
            () => _dbContext.Reports.CountAsync(
                r => r.ReceivedAt >= now.AddHours(-24), cancellationToken)));

        // — المهام (incident.view أو team.view حسب مسار القراءة في الخدمات) —
        var canTasks = Can("incident.view", "team.view");
        indicators.Add(await CountAsync(
            "tasks_overdue",
            "مهام متأخرة",
            "استحقاق مضى والمهمة ما زالت مفتوحة",
            canTasks,
            "incident.view أو team.view",
            () => _dbContext.Tasks.CountAsync(
                t => !t.IsArchived
                    && t.DueAt != null
                    && t.DueAt < now
                    && OpenTaskStatuses.Contains(t.Status),
                cancellationToken)));

        indicators.Add(await CountAsync(
            "tasks_in_progress",
            "مهام قيد التنفيذ",
            "الحالة InProgress الآن",
            canTasks,
            "incident.view أو team.view",
            () => _dbContext.Tasks.CountAsync(
                t => !t.IsArchived && t.Status == TaskStatus.InProgress, cancellationToken)));

        indicators.Add(await CountAsync(
            "tasks_awaiting_approval",
            "إنجازات بانتظار الاعتماد",
            "منجزة ولم يُعتمد إنجازها بعد",
            canTasks,
            "incident.view أو task.approve",
            () => _dbContext.Tasks.CountAsync(
                t => !t.IsArchived && t.Status == TaskStatus.Completed && t.ApprovedBy == null,
                cancellationToken)));

        // — الخدمات المتأثرة (service.view) —
        indicators.Add(await CountAsync(
            "service_outages_active",
            "انقطاعات خدمات نشطة",
            "لم تُستعد بعد — تمنع الإغلاق الاعتيادي (R-02)",
            Can("service.view"),
            "service.view",
            () => _dbContext.ServiceDisruptions.CountAsync(
                d => d.Status == ServiceDisruptionStatus.Active, cancellationToken)));

        // — التنسيق (liaison.view) —
        indicators.Add(await CountAsync(
            "coordination_open",
            "طلبات تنسيق مفتوحة",
            "حالة Requested أو Ongoing لدى الجهات",
            Can("liaison.view"),
            "liaison.view",
            () => _dbContext.CoordinationRequests.CountAsync(
                c => c.Status == CoordinationStatus.Requested || c.Status == CoordinationStatus.Ongoing,
                cancellationToken)));

        // — الأضرار (incident.view — قراءة الأضرار خلفها في DamageService) —
        indicators.Add(await CountAsync(
            "damages_unrepaired",
            "أضرار قيد المعالجة",
            "حالة الإصلاح Open أو InProgress",
            canIncidents,
            "incident.view",
            () => _dbContext.DamageAssessments.CountAsync(
                d => d.RemediationStatus != DamageRemediationStatus.Completed, cancellationToken)));

        // — الفرق (team.view) —
        indicators.Add(await CountAsync(
            "teams_available",
            "فرق متاحة الآن",
            "إتاحة Available وجاهزة للإسناد",
            Can("team.view"),
            "team.view",
            () => _dbContext.Teams.CountAsync(
                t => !t.IsArchived && t.Status == TeamStatus.Available, cancellationToken)));

        // — صندوق المستخدم (notif.view) —
        indicators.Add(await CountAsync(
            "my_unread_notifications",
            "إشعاراتي غير المقروءة",
            "صندوق داخل التطبيق (D-09)",
            Can("notif.view"),
            "notif.view",
            () => _dbContext.Notifications.CountAsync(
                n => n.UserId == actorUserId && !n.IsRead, cancellationToken)));

        // — جداول مصغّرة: آخر البلاغات والحوادث (5) خلف صلاحياتها —
        var latestReports = canReports
            ? await _dbContext.Reports
                .AsNoTracking()
                .OrderByDescending(r => r.ReceivedAt)
                .Take(5)
                .Select(r => new LatestReportRow(
                    r.ReferenceNo, r.ReceivedAt, r.Channel, r.VerificationStatus))
                .ToListAsync(cancellationToken)
            : [];

        var latestIncidents = canIncidents
            ? await _dbContext.Incidents
                .AsNoTracking()
                .Where(i => !i.IsArchived)
                .OrderByDescending(i => i.CreatedAt)
                .Take(5)
                .Select(i => new LatestIncidentRow(
                    i.Id, i.ReferenceNo, i.Title, i.Status, i.Severity, i.CreatedAt))
                .ToListAsync(cancellationToken)
            : [];

        // — زمن الاستجابة: متوسط فعلي لمن بدأ استجابته (دقائق) —
        double? averageResponseMinutes = null;
        if (canIncidents)
        {
            var responded = await _dbContext.Incidents
                .AsNoTracking()
                .Where(i => !i.IsArchived && i.ResponseStartedAt != null)
                .Select(i => new
                {
                    i.CreatedAt,
                    i.ResponseStartedAt,
                })
                .ToListAsync(cancellationToken);

            if (responded.Count > 0)
            {
                averageResponseMinutes = responded
                    .Average(r => (r.ResponseStartedAt!.Value - r.CreatedAt).TotalMinutes);
            }
        }

        return new DashboardSnapshot(
            indicators,
            latestReports,
            latestIncidents,
            canReports,
            canIncidents,
            averageResponseMinutes,
            now);
    }

    /// <summary>
    /// بلاطة واحدة: استعلام مباشر إن توفّرت الصلاحية، وإلا بلاطة «غير متاح»
    /// تذكر الأكواد الناقصة (لا رقم مُفترض يُصدَّق).
    /// </summary>
    private static async Task<IndicatorTile> CountAsync(
        string key,
        string title,
        string hint,
        bool isAvailable,
        string permissionLabel,
        Func<Task<int>> query)
    {
        if (!isAvailable)
        {
            return new IndicatorTile(
                key,
                title,
                "—",
                $"غير متاح لدورك — يتطلب: {permissionLabel}",
                false);
        }

        var count = await query();
        return new IndicatorTile(key, title, count.ToString("0"), hint, true);
    }
}
