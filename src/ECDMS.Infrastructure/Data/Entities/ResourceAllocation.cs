using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// تخصيص مورد لمهمة — docs/phase-0/07 (ج4): الكمية تُخصم من المتاح داخل معاملة بقفل صف
/// (T-07/T-08: التخصيص الزائد والمتزامن مرفوضان)، والاسترجاع يعيد الكمية ويوثّق الوقت.
/// الفهرس الجزئي على التخصيصات النشطة (returned_at IS NULL) كما في 07 د.
/// (V2 المرحلة الأولى: تم إضافة <see cref="AllocationContext"/> للتمييز بين الاستخدام اليومي والاستخدام في الكوارث.)
/// </summary>
public sealed class ResourceAllocation
{
    public Guid Id { get; set; }

    public Guid ResourceId { get; set; }

    public Resource Resource { get; set; } = null!;

    public Guid TaskId { get; set; }

    public WorkTask Task { get; set; } = null!;

    /// <summary>الكمية المخصّصة — موجبة دائماً.</summary>
    public int Quantity { get; set; }

    public DateTimeOffset AllocatedAt { get; set; }

    public Guid AllocatedBy { get; set; }

    /// <summary>وقت الاسترجاع — فارغ بينما التخصيص ساري.</summary>
    public DateTimeOffset? ReturnedAt { get; set; }

    public Guid? ReturnedBy { get; set; }

    /// <summary>سياق التخصيص — استخدام بلدي يومي أم استجابة للكوارث (V2 المرحلة الأولى).</summary>
    public AllocationContext AllocationContext { get; set; } = AllocationContext.DailyMunicipal;
}
