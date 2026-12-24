using ECDMS.Application.Identity;
using ECDMS.Application.Risk;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Risk;

/// <summary>
/// تنفيذ تقييم المخاطر (وثائق 07 أ3 و04 ب — I2): درجات معايير نشطة تُحسب آلياً
/// موزونة على 100، والنتيجة اليدوية لا تُقبل بلا سبب تجاوز مكتوب، وكل تقييم جديد
/// يعلّم السابق بائعاً («آخر تقييم = الأحدث»)، والاعتماد خلف risk.approve مرة واحدة.
/// </summary>
public sealed class RiskAssessmentService : IRiskAssessmentService
{
    private static readonly HashSet<string> AllowedKinds = new(StringComparer.Ordinal)
    {
        "Initial",
        "Field",
    };

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;

    public RiskAssessmentService(EcdmsDbContext dbContext, IPermissionService permissions)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    public async Task<IReadOnlyList<RiskAssessmentView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "incident.view", cancellationToken);

        var incidentExists = await _dbContext.Incidents
            .AsNoTracking()
            .AnyAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken);
        if (!incidentExists)
        {
            throw new DomainException("الحادث غير موجود أو مؤرشف.");
        }

        var rows = await _dbContext.RiskAssessments
            .AsNoTracking()
            .Where(a => a.IncidentId == incidentId)
            .OrderByDescending(a => a.AssessedAt)
            .ToListAsync(cancellationToken);

        return rows.Select(ToView).ToList();
    }

    public async Task<RiskAssessmentView> AssessAsync(
        Guid actorUserId,
        Guid incidentId,
        string kind,
        IReadOnlyDictionary<string, int> criterionScores,
        int? manualScore,
        string? manualOverrideReason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criterionScores);
        await _permissions.EnsureAsync(actorUserId, "risk.assess", cancellationToken);

        if (!AllowedKinds.Contains(kind ?? string.Empty))
        {
            throw new DomainException("نوع التقييم غير معروف — Initial أو Field فقط.");
        }

        var incidentExists = await _dbContext.Incidents
            .AnyAsync(i => i.Id == incidentId && !i.IsArchived, cancellationToken);
        if (!incidentExists)
        {
            throw new DomainException("الحادث غير موجود أو مؤرشف.");
        }

        if (criterionScores.Count == 0)
        {
            throw new DomainException("لم تُدخل أي درجات معايير — التقييم الفارغ مرفوض.");
        }

        var criteria = await _dbContext.RiskCriteria
            .AsNoTracking()
            .Where(c => c.IsActive && !c.IsArchived)
            .ToListAsync(cancellationToken);
        var byCode = criteria.ToDictionary(c => c.Code, StringComparer.Ordinal);

        var weightedSum = 0;
        var weightedMax = 0;
        var normalized = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (code, score) in criterionScores)
        {
            if (!byCode.TryGetValue(code, out var criterion))
            {
                throw new DomainException($"معيار غير معروف أو غير فعّال ({code}).");
            }

            if (score < 0 || score > criterion.MaxScore)
            {
                throw new DomainException(
                    $"درجة المعيار «{criterion.NameAr}» خارج النطاق (0 … {criterion.MaxScore}).");
            }

            normalized[criterion.Code] = score;
            weightedSum += score * criterion.Weight;
            weightedMax += criterion.MaxScore * criterion.Weight;
        }

        if (weightedMax == 0)
        {
            throw new DomainException("لا معايير نشطة لحساب التقييم — راجع إعدادات المخاطر.");
        }

        var autoScore = (int)Math.Round(weightedSum * 100.0 / weightedMax, MidpointRounding.AwayFromZero);

        var overrideReason = string.IsNullOrWhiteSpace(manualOverrideReason)
            ? null
            : manualOverrideReason.Trim();

        if (manualScore is not null)
        {
            if (manualScore is < 0 or > 100)
            {
                throw new DomainException("النتيجة اليدوية خارج النطاق (0 … 100).");
            }

            if (overrideReason is null)
            {
                throw new DomainException(
                    "النتيجة اليدوية لا تُقبل بلا سبب تجاوز مكتوب (توثيق التعديل اليدوي).");
            }
        }

        // الأحدث يبطل السابق — كل التقييمات النشطة السابقة تصبح بائعة.
        var previous = await _dbContext.RiskAssessments
            .Where(a => a.IncidentId == incidentId && !a.IsStale)
            .ToListAsync(cancellationToken);
        foreach (var stale in previous)
        {
            stale.IsStale = true;
        }

        var assessment = new RiskAssessment
        {
            Id = Guid.NewGuid(),
            IncidentId = incidentId,
            Kind = kind!,
            CriteriaScoresJson = System.Text.Json.JsonSerializer.Serialize(normalized),
            AutoScore = autoScore,
            ManualScore = manualScore,
            ManualOverrideReason = overrideReason,
            AssessedBy = actorUserId,
            AssessedAt = DateTimeOffset.UtcNow,
        };
        _dbContext.RiskAssessments.Add(assessment);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(assessment);
    }

    public async Task<RiskAssessmentView> ApproveAsync(
        Guid actorUserId,
        Guid assessmentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "risk.approve", cancellationToken);

        var assessment = await _dbContext.RiskAssessments
            .FirstOrDefaultAsync(a => a.Id == assessmentId, cancellationToken)
            ?? throw new DomainException("التقييم غير موجود.");

        if (assessment.ApprovedBy is not null)
        {
            throw new DomainException("هذا التقييم معتمد مسبقاً — الاعتماد مرة واحدة فقط.");
        }

        assessment.ApprovedBy = actorUserId;
        assessment.ApprovedAt = DateTimeOffset.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(assessment);
    }

    public async Task<IReadOnlyList<RiskCriterionOption>> GetCriteriaAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "risk.assess", cancellationToken);

        var criteria = await _dbContext.RiskCriteria
            .AsNoTracking()
            .Where(c => c.IsActive && !c.IsArchived)
            .OrderBy(c => c.NameAr)
            .Select(c => new { c.Code, c.NameAr, c.Weight, c.MaxScore })
            .ToListAsync(cancellationToken);

        return criteria
            .Select(c => new RiskCriterionOption(c.Code, c.NameAr, c.Weight, c.MaxScore))
            .ToList();
    }

    private static RiskAssessmentView ToView(RiskAssessment assessment) =>
        new(
            assessment.Id,
            assessment.IncidentId,
            assessment.Kind,
            assessment.CriteriaScoresJson,
            assessment.AutoScore,
            assessment.ManualScore,
            assessment.ManualOverrideReason,
            assessment.EffectiveScore,
            assessment.AssessedBy,
            assessment.AssessedAt,
            assessment.ApprovedBy,
            assessment.ApprovedAt,
            assessment.IsStale);
}
