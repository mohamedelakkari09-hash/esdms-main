namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// سجل صيانة الأصل — (V2 المرحلة الأولى): يُسجل الصيانات الدورية والإصلاحات لكل مركبة أو معدة
/// مع ربطها بالتكلفة والمدة والحالة. يُمكّن من تتبع متى تحتاج كل أصل صيانة كبرى أو استبدال.
/// </summary>
public sealed class AssetMaintenance
{
    public Guid Id { get; set; }

    public Guid ResourceId { get; set; }

    public Resource Resource { get; set; } = null!;

    /// <summary>تاريخ الصيانة.</summary>
    public DateTimeOffset MaintenanceDate { get; set; }

    /// <summary>نوع الصيانة (دورية، إصلاح طارئ، فحص، إلخ).</summary>
    public string MaintenanceType { get; set; } = string.Empty;

    /// <summary>تكلفة الصيانة بالعملة المحلية.</summary>
    public decimal Cost { get; set; }

    /// <summary>المدة المتوقعة بال أيام.</summary>
    public int? DurationDays { get; set; }

    /// <summary>تاريخ الانتهاء الفعلي للصيانة.</summary>
    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>ملاحظات حول الصيانة وحالة الأصل بعد التنفيذ.</summary>
    public string? Notes { get; set; }

    /// <summary>من نفذ الصيانة (معرف المستخدم).</summary>
    public Guid? PerformedBy { get; set; }
}
