using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// حادث — docs/phase-0/07 أ2: رقم مرجعي INC-YYYY-NNNN يولّد داخل المعاملة، وحالة تسير
/// على ماكينة دورة الحياة (قواعد 04 ب) وخطورة تُغيَّر بعملية منفصلة بسبب إلزامي (R-05).
/// الإغلاق لا يحذف بيانات؛ «الحذف» الفعلي أرشفة (R-07).
/// </summary>
public sealed class Incident
{
    public Guid Id { get; set; }

    /// <summary>رقم مرجعي فريد مثل <c>INC-2026-0001</c>.</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    public Guid? IncidentTypeId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string? Address { get; set; }

    public decimal? Lat { get; set; }

    public decimal? Lon { get; set; }

    /// <summary>حدود/نطاق الحادث (JSONB) — يُملأ مع وحدة GIS ويظل عموداً من الآن (07 و).</summary>
    public string? GeoAreaJson { get; set; }

    public SeverityLevel Severity { get; set; } = SeverityLevel.Medium;

    public IncidentStatus Status { get; set; } = IncidentStatus.New;

    /// <summary>بداية الحادث الفعلية (يدخلها المُبلِّغ أو يُشتق).</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>وقت الاكتشاف/التسجيل.</summary>
    public DateTimeOffset DiscoveredAt { get; set; }

    public Guid? DepartmentId { get; set; }

    public Guid? ResponsibleUserId { get; set; }

    /// <summary>الفريق القائد — يُربط في مرحلة الفرق (04 المرحلة الرابعة).</summary>
    public Guid? LeadTeamId { get; set; }

    public DateTimeOffset? ResponseStartedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    /// <summary>سبب الإغلاق النصي (إلزامي ≥ 10 أحرف — قاعدة R-02).</summary>
    public string? CloseReason { get; set; }

    /// <summary>سبب إعادة الفتح (إلزامي — قاعدة R-03).</summary>
    public string? ReopenReason { get; set; }

    public bool IsDemo { get; set; }

    public bool IsArchived { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public IncidentType? IncidentType { get; set; }

    public List<IncidentStatusHistory> StatusHistory { get; set; } = [];

    public List<RiskAssessment> RiskAssessments { get; set; } = [];

    public List<ReportIncident> ReportIncidents { get; set; } = [];
}
