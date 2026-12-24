namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// نوع الأزمة — شجرة قابلة للتهيئة (docs/phase-0/07 أ2): تصنيف أولي من reference_data
/// (rtype=incident_category) وحقول تخصصية عبر JSONB تُضبط لاحقاً حسب النوع.
/// </summary>
public sealed class IncidentType
{
    public Guid Id { get; set; }

    /// <summary>كود ثابت فريد مثل <c>spill</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    /// <summary>النوع الأب — يدعم شجرة تصنيفات دون حلقة.</summary>
    public Guid? ParentId { get; set; }

    /// <summary>كود التصنيف من reference_data (Natural/Environmental/Infrastructure/Multi).</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>مخطط الحقول المتخصصة (JSONB) — يُستخدم لاحقاً مع incident_custom_values.</summary>
    public string? CustomFieldsSchemaJson { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>ترتيب العرض.</summary>
    public int Sort { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public IncidentType? Parent { get; set; }

    public List<IncidentType> Children { get; set; } = [];

    public List<IncidentReport> Reports { get; set; } = [];

    public List<Incident> Incidents { get; set; } = [];
}
