using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// انقطاع خدمة متأثر بحادث — docs/phase-0/07 (ج5): نطاق التأثير والإجراء المخطط ووقتا
/// الانقطاع والاستعادة؛ الفهرس (service_id, status) كما في 07 د. استعادة الخدمة
/// خلف <c>service.restore</c> وتُشترط لـR-02 عند إغلاق الحادث.
/// </summary>
public sealed class ServiceDisruption
{
    public Guid Id { get; set; }

    public Guid ServiceId { get; set; }

    public MunicipalService Service { get; set; } = null!;

    public Guid IncidentId { get; set; }

    public Incident Incident { get; set; } = null!;

    /// <summary>نطاق التأثير (حي/محور/عدد المتقنيين…).</summary>
    public string? ImpactScope { get; set; }

    /// <summary>الوحدة المسؤولة عن الاستعادة.</summary>
    public string? ResponsibleUnit { get; set; }

    /// <summary>الإجراء المخطط للاستعادة.</summary>
    public string? PlannedAction { get; set; }

    public DateTimeOffset OutageStart { get; set; }

    /// <summary>وقت الاستعادة — يُملأ مع تغيير الحالة إلى Restored.</summary>
    public DateTimeOffset? RestoredAt { get; set; }

    public ServiceDisruptionStatus Status { get; set; } = ServiceDisruptionStatus.Active;

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid CreatedBy { get; set; }
}
