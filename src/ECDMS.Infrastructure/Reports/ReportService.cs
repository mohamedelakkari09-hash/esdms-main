using System.Text.Json;
using ECDMS.Application.Reports;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Reports;

/// <summary>
/// تنفيذ دورة البلاغ على قاعدة حقيقية خلف <c>report.*</c> (وثائق 04 ج و08):
/// إنشاء بقيد تحقق صارم برقم فريد داخل المعاملة، مراجعة واستكمال، قرار قبول/رفض
/// يحفظ سببه مع البلاغ، تحويل إلى حادث يمنع تكراره، وربط بحادث قائم بمنع الرابط
/// المكرر — مع اقتراح نظائر عند الإنشاء لا يمنع التسجيل أبداً (T-17).
/// كل إجراء يُدوَّن في audit_logs باسم المنفّذ؛ لا يُحذف بلاغ (أرشفة فقط).
/// </summary>
public sealed class ReportService : IReportService
{
    private const int MinDescriptionLength = 10;
    private const int MinTitleLength = 10;

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public ReportService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<ReportCreationResult> CreateAsync(
        Guid actorUserId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _permissions.EnsureAsync(actorUserId, "report.create", cancellationToken);

        var description = (request.Description ?? string.Empty).Trim();
        if (description.Length < MinDescriptionLength)
        {
            throw new DomainException(
                $"وصف البلاغ مطلوب (بحد أدنى {MinDescriptionLength} أحرف) — بلا وصف كافٍ لا يكتمل التحقق.");
        }

        var type = await _dbContext.IncidentTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(
                t => t.Id == request.IncidentTypeId && t.IsActive && !t.IsArchived,
                cancellationToken)
            ?? throw new DomainException("نوع الأزمة غير موجود أو غير فعّال — اختر نوعاً من القائمة.");

        var channel = (request.Channel ?? string.Empty).Trim();
        var channelValid = await _dbContext.ReferenceData
            .AsNoTracking()
            .AnyAsync(r => r.Rtype == "report_channel" && r.Code == channel && r.IsActive, cancellationToken);
        if (!channelValid)
        {
            throw new DomainException($"قناة استقبال غير معروفة ({channel}) — راجع القوائم المرجعية.");
        }

        EnsureValidCoordinates(request.Lat, request.Lon);

        // T-17: النظائر تُقترح للمشغّل بعد الإنشاء — لا منع صامت أبداً.
        var similar = await FindSimilarAsync(request.IncidentTypeId, description, request.Address, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var report = new IncidentReport
        {
            Id = Guid.NewGuid(),
            ReceivedAt = now,
            Channel = channel,
            ReporterName = NullIfBlank(request.ReporterName),
            ReporterContact = NullIfBlank(request.ReporterContact),
            IncidentTypeId = request.IncidentTypeId,
            Description = description,
            Address = NullIfBlank(request.Address),
            Lat = request.Lat,
            Lon = request.Lon,
            SourceKind = string.IsNullOrWhiteSpace(request.SourceKind) ? "Report" : request.SourceKind.Trim(),
            CompletenessScore = ComputeCompleteness(description, request),
            VerificationStatus = ReportVerificationStatus.Received,
            CreatedAt = now,
            CreatedBy = actorUserId,
        };

        await using (var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            report.ReferenceNo = await ReferenceNumberGenerator.NextAsync(
                _dbContext,
                "RPT",
                like => _dbContext.Reports.CountAsync(r => r.ReferenceNo.StartsWith(like), cancellationToken),
                cancellationToken);

            _dbContext.Reports.Add(report);

            await _audit.WriteAsync(new AuditEntry(
                "report.created",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "IncidentReport",
                report.Id.ToString(),
                null,
                JsonSerializer.Serialize(new
                {
                    report.ReferenceNo,
                    Type = type.Code,
                    report.Channel,
                    report.Description,
                }),
                null),
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new ReportCreationResult(ToView(report, type.NameAr, null), similar);
    }

    public async Task<ReportFormOptions> GetFormOptionsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.create", cancellationToken);

        var types = await _dbContext.IncidentTypes
            .AsNoTracking()
            .Where(t => t.IsActive && !t.IsArchived)
            .OrderBy(t => t.Sort)
            .ThenBy(t => t.NameAr)
            .Select(t => new { t.Id, t.Code, t.NameAr, t.Category })
            .ToListAsync(cancellationToken);

        var channels = await _dbContext.ReferenceData
            .AsNoTracking()
            .Where(r => r.Rtype == "report_channel" && r.IsActive)
            .OrderBy(r => r.Sort)
            .ThenBy(r => r.NameAr)
            .Select(r => new { r.Code, r.NameAr })
            .ToListAsync(cancellationToken);

        return new ReportFormOptions(
            types.Select(t => new IncidentTypeOption(t.Id, t.Code, t.NameAr, t.Category)).ToList(),
            channels.Select(c => new ChannelOption(c.Code, c.NameAr)).ToList());
    }

    public async Task<IReadOnlyList<ReportView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.view_all", cancellationToken);

        var rows = await _dbContext.Reports
            .AsNoTracking()
            .Where(r => !r.IsArchived)
            .OrderByDescending(r => r.ReceivedAt)
            .Select(r => new
            {
                Report = r,
                TypeName = r.IncidentType != null ? r.IncidentType.NameAr : null,
                IncidentRef = r.Incident != null ? r.Incident.ReferenceNo : null,
            })
            .ToListAsync(cancellationToken);

        return rows.Select(row => ToView(row.Report, row.TypeName, row.IncidentRef)).ToList();
    }

    public async Task<ReportView> GetAsync(
        Guid actorUserId,
        Guid reportId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.view_all", cancellationToken);
        return await LoadViewAsync(reportId, cancellationToken);
    }

    public async Task<ReportView> StartReviewAsync(
        Guid actorUserId,
        Guid reportId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.review", cancellationToken);

        var report = await FindAsync(reportId, cancellationToken);
        if (report.VerificationStatus != ReportVerificationStatus.Received)
        {
            throw new DomainException("المراجعة تبدأ من بلاغ حديث الاستقبال فقط.");
        }

        report.VerificationStatus = ReportVerificationStatus.UnderReview;
        Touch(report, actorUserId);

        await WriteAuditAsync("report.review_started", actorUserId, report, null, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(report, report.IncidentType?.NameAr, null);
    }

    public async Task<ReportView> RequestMoreInfoAsync(
        Guid actorUserId,
        Guid reportId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.review", cancellationToken);

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("طلب الاستكمال يوجب نصاً يشرح الناقص — يُدوَّن مع البلاغ.");
        }

        var report = await FindAsync(reportId, cancellationToken);
        if (report.VerificationStatus != ReportVerificationStatus.UnderReview)
        {
            throw new DomainException("طلب الاستكمال متاح من حالة «قيد المراجعة» فقط.");
        }

        report.VerificationStatus = ReportVerificationStatus.NeedMoreInfo;
        Touch(report, actorUserId);

        await WriteAuditAsync("report.more_info_requested", actorUserId, report, reason.Trim(), cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(report, report.IncidentType?.NameAr, null);
    }

    public async Task<ReportView> CompleteInfoAsync(
        Guid actorUserId,
        Guid reportId,
        string? notes,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.edit", cancellationToken);

        var report = await FindAsync(reportId, cancellationToken);
        if (report.VerificationStatus != ReportVerificationStatus.NeedMoreInfo)
        {
            throw new DomainException("الاستكمال متاح من حالة «بحاجة إلى استكمال» فقط.");
        }

        report.VerificationStatus = ReportVerificationStatus.UnderReview;
        Touch(report, actorUserId);

        await WriteAuditAsync(
            "report.info_completed",
            actorUserId,
            report,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(report, report.IncidentType?.NameAr, null);
    }

    public async Task<ReportView> DecideAsync(
        Guid actorUserId,
        Guid reportId,
        ReportDecision decision,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.verify", cancellationToken);

        var report = await FindAsync(reportId, cancellationToken);
        if (report.VerificationStatus != ReportVerificationStatus.UnderReview)
        {
            throw new DomainException("قرار التحقق متاح من حالة «قيد المراجعة» فقط.");
        }

        var normalizedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        if (decision == ReportDecision.Rejected)
        {
            if (normalizedReason is null)
            {
                throw new DomainException("قرار الرفض يوجب سبباً مكتوباً يبقى مع البلاغ (لا حذف للمرفوض).");
            }

            report.VerificationStatus = ReportVerificationStatus.Rejected;
            report.DecisionReason = normalizedReason;
        }
        else
        {
            report.VerificationStatus = ReportVerificationStatus.Verified;
            report.DecisionReason = null;
        }

        Touch(report, actorUserId);

        await WriteAuditAsync(
            decision == ReportDecision.Verified ? "report.verified" : "report.rejected",
            actorUserId,
            report,
            normalizedReason,
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(report, report.IncidentType?.NameAr, null);
    }

    public async Task<ReportView> ConvertToIncidentAsync(
        Guid actorUserId,
        Guid reportId,
        ConvertReportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _permissions.EnsureAsync(actorUserId, "report.convert", cancellationToken);

        var report = await FindAsync(reportId, cancellationToken);
        if (report.VerificationStatus != ReportVerificationStatus.Verified)
        {
            throw new DomainException("التحويل إلى حادث يتطلب بلاغاً متحققاً منه (Verified).");
        }

        if (report.IncidentId is not null
            || await _dbContext.ReportIncidents.AnyAsync(x => x.ReportId == report.Id, cancellationToken))
        {
            throw new DomainException("هذا البلاغ محوّل إلى حادث مسبقاً — يُمنع التحويل المكرر.");
        }

        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length < MinTitleLength)
        {
            throw new DomainException($"عنوان الحادث مطلوب (بحد أدنى {MinTitleLength} أحرف).");
        }

        var description = string.IsNullOrWhiteSpace(request.Description)
            ? report.Description
            : request.Description.Trim();

        var now = DateTimeOffset.UtcNow;
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            IncidentTypeId = report.IncidentTypeId,
            Title = title,
            Description = description,
            Address = NullIfBlank(request.Address) ?? report.Address,
            Lat = request.Lat ?? report.Lat,
            Lon = request.Lon ?? report.Lon,
            Severity = request.Severity,
            Status = IncidentStatus.Confirmed, // مؤكد بموجب التحقق من البلاغ (خريطة 04 أ)
            DiscoveredAt = now,
            CreatedAt = now,
            CreatedBy = actorUserId,
        };

        await using (var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            incident.ReferenceNo = await ReferenceNumberGenerator.NextAsync(
                _dbContext,
                "INC",
                like => _dbContext.Incidents.CountAsync(i => i.ReferenceNo.StartsWith(like), cancellationToken),
                cancellationToken);

            _dbContext.Incidents.Add(incident);

            // ميلاد الحادث في السجل الزمني (تحويل = تأكيد) — سجل يُضاف لا يُعدَّل (R-04).
            _dbContext.IncidentStatusHistory.Add(new IncidentStatusHistory
            {
                Id = Guid.NewGuid(),
                IncidentId = incident.Id,
                FromStatus = IncidentStatus.New,
                ToStatus = IncidentStatus.Confirmed,
                ChangedBy = actorUserId,
                ChangedByUsername = await UsernameOfAsync(actorUserId, cancellationToken),
                ChangedAt = now,
                Reason = $"تحويل البلاغ {report.ReferenceNo} إلى حادث",
            });

            report.IncidentId = incident.Id;
            Touch(report, actorUserId);

            _dbContext.ReportIncidents.Add(new ReportIncident
            {
                ReportId = report.Id,
                IncidentId = incident.Id,
                LinkKind = "Converted",
                LinkedAt = now,
                LinkedBy = actorUserId,
            });

            await _audit.WriteAsync(new AuditEntry(
                "report.converted",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "IncidentReport",
                report.Id.ToString(),
                JsonSerializer.Serialize(new { report.ReferenceNo, Incident = (string?)null }),
                JsonSerializer.Serialize(new { report.ReferenceNo, Incident = incident.ReferenceNo }),
                title),
                cancellationToken);

            await _dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ToView(report, report.IncidentType?.NameAr, incident.ReferenceNo);
    }

    public async Task<ReportView> LinkToIncidentAsync(
        Guid actorUserId,
        Guid reportId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.convert", cancellationToken);

        var report = await FindAsync(reportId, cancellationToken);

        if (report.VerificationStatus
            is not (ReportVerificationStatus.UnderReview
                or ReportVerificationStatus.Verified
                or ReportVerificationStatus.Linked))
        {
            throw new DomainException(
                "ربط البلاغ بحادث قائم متاح بعد المراجعة أو القبول — لا من حالة استقبال أو رفض.");
        }

        var incident = await _dbContext.Incidents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken)
            ?? throw new DomainException("الحادث المطلوب ربطه غير موجود أو مؤرشف.");

        if (await _dbContext.ReportIncidents.AnyAsync(
                x => x.ReportId == report.Id && x.IncidentId == incident.Id,
                cancellationToken))
        {
            throw new DomainException("هذا البلاغ مرتبط بهذا الحادث مسبقاً — يُمنع الرابط المكرر.");
        }

        if (report.IncidentId is Guid convertedTo && convertedTo != incident.Id)
        {
            throw new DomainException("البلاغ محوّل إلى حادث آخر — لا يُربط بحادث ثانٍ.");
        }

        var now = DateTimeOffset.UtcNow;
        report.IncidentId ??= incident.Id;
        report.VerificationStatus = ReportVerificationStatus.Linked;
        Touch(report, actorUserId);

        _dbContext.ReportIncidents.Add(new ReportIncident
        {
            ReportId = report.Id,
            IncidentId = incident.Id,
            LinkKind = "Related",
            LinkedAt = now,
            LinkedBy = actorUserId,
        });

        await _audit.WriteAsync(new AuditEntry(
            "report.linked",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "IncidentReport",
            report.Id.ToString(),
            JsonSerializer.Serialize(new { report.ReferenceNo, Incident = (string?)null }),
            JsonSerializer.Serialize(new { report.ReferenceNo, Incident = incident.ReferenceNo }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(report, report.IncidentType?.NameAr, incident.ReferenceNo);
    }

    public async Task<ReportView> LinkToIncidentByReferenceAsync(
        Guid actorUserId,
        string reportReferenceNo,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "report.convert", cancellationToken);

        var normalized = (reportReferenceNo ?? string.Empty).Trim();
        var reportId = await _dbContext.Reports
            .Where(r => r.ReferenceNo == normalized && !r.IsArchived)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException($"بلاغ غير معروف برقم «{normalized}» — راجع الرقم في السجل.");

        return await LinkToIncidentAsync(actorUserId, reportId, incidentId, cancellationToken);
    }

    /// <summary>نظائر محتملة: نفس النوع + (وصف مطابق أو عنوان مطابق) — اقتراح لا منع (T-17).</summary>
    private async Task<IReadOnlyList<ReportView>> FindSimilarAsync(
        Guid incidentTypeId,
        string description,
        string? address,
        CancellationToken cancellationToken)
    {
        var candidates = await _dbContext.Reports
            .AsNoTracking()
            .Where(r => !r.IsArchived
                && r.IncidentTypeId == incidentTypeId
                && r.VerificationStatus != ReportVerificationStatus.Rejected)
            .OrderByDescending(r => r.ReceivedAt)
            .Take(50)
            .Select(r => new
            {
                Report = r,
                TypeName = r.IncidentType != null ? r.IncidentType.NameAr : null,
            })
            .ToListAsync(cancellationToken);

        return candidates
            .Where(x => SameText(x.Report.Description, description)
                || (address is not null && SameText(x.Report.Address, address)))
            .Select(x => ToView(x.Report, x.TypeName, null))
            .Take(5)
            .ToList();

        static bool SameText(string? left, string? right) =>
            !string.IsNullOrWhiteSpace(left)
            && !string.IsNullOrWhiteSpace(right)
            && string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private async Task<IncidentReport> FindAsync(Guid reportId, CancellationToken cancellationToken) =>
        await _dbContext.Reports
            .Include(r => r.IncidentType)
            .FirstOrDefaultAsync(r => r.Id == reportId && !r.IsArchived, cancellationToken)
        ?? throw new DomainException("البلاغ غير موجود أو مؤرشف.");

    private async Task<ReportView> LoadViewAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var row = await _dbContext.Reports
            .AsNoTracking()
            .Where(r => r.Id == reportId && !r.IsArchived)
            .Select(r => new
            {
                Report = r,
                TypeName = r.IncidentType != null ? r.IncidentType.NameAr : null,
                IncidentRef = r.Incident != null ? r.Incident.ReferenceNo : null,
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("البلاغ غير موجود أو مؤرشف.");

        return ToView(row.Report, row.TypeName, row.IncidentRef);
    }

    private async Task WriteAuditAsync(
        string action,
        Guid actorUserId,
        IncidentReport report,
        string? reason,
        CancellationToken cancellationToken)
    {
        await _audit.WriteAsync(new AuditEntry(
            action,
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "IncidentReport",
            report.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                report.ReferenceNo,
                Status = report.VerificationStatus.ToString(),
                report.DecisionReason,
            }),
            reason),
            cancellationToken);
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static void EnsureValidCoordinates(decimal? lat, decimal? lon)
    {
        if (lat is < -90 or > 90)
        {
            throw new DomainException("خط العرض خارج النطاق المسموح (−90 … 90).");
        }

        if (lon is < -180 or > 180)
        {
            throw new DomainException("خط الطول خارج النطاق المسموح (−180 … 180).");
        }
    }

    private static int ComputeCompleteness(string description, CreateReportRequest request)
    {
        var score = 40; // الوصف والنوع إلزاميان (لا يكتمل أقل منهما).
        if (!string.IsNullOrWhiteSpace(request.Address)) score += 15;
        if (request.Lat is not null && request.Lon is not null) score += 15;
        if (!string.IsNullOrWhiteSpace(request.ReporterName)) score += 15;
        if (!string.IsNullOrWhiteSpace(request.ReporterContact)) score += 15;
        _ = description; // الوصف جزء من الأساس المحسوب أعلاه.
        return score;
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Touch(IncidentReport report, Guid actorUserId)
    {
        report.UpdatedAt = DateTimeOffset.UtcNow;
        report.UpdatedBy = actorUserId;
    }

    private static ReportView ToView(IncidentReport report, string? typeName, string? incidentReferenceNo) =>
        new(
            report.Id,
            report.ReferenceNo,
            report.ReceivedAt,
            report.Channel,
            report.ReporterName,
            report.ReporterContact,
            report.IncidentTypeId,
            typeName,
            report.Description,
            report.Address,
            report.Lat,
            report.Lon,
            report.CompletenessScore,
            report.VerificationStatus,
            report.IncidentId,
            incidentReferenceNo,
            report.DecisionReason);
}
