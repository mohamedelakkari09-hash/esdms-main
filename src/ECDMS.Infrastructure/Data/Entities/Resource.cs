using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// مورد — docs/phase-0/07 (ج4): مخزون كمّي متاح؛ المورد الخارجي لا يُخصَّص بل يُطلب دعمه
/// عبر التنسيق (قيد تطبيقي في الخدمة). الرصيد المتاح لا يتجاوز الإجمالي (CHECK + خدمة بمعاملة).
/// (V2 المرحلة الأولى: تم توسعة الكيان ليضمّ حقول دورة حياة الأصل البلدي متعدد الأغراض.)
/// </summary>
public sealed class Resource
{
    public Guid Id { get; set; }

    /// <summary>كود فريد مثل <c>VEH-01</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public ResourceKind Kind { get; set; }

    public int QuantityTotal { get; set; }

    /// <summary>الرصيد المتاح — لا يتجاوز الإجمالي ولا ينزل تحت الصفر.</summary>
    public int QuantityAvailable { get; set; }

    public ResourceOwnerKind OwnerKind { get; set; } = ResourceOwnerKind.Internal;

    public string? StorageLocation { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public List<ResourceAllocation> Allocations { get; set; } = [];

    // ═══ حقول دورة حياة الأصل (V2 المرحلة الأولى — إدارة المخزون البلدي للأصول) ═══

    /// <summary>تاريخ الاقتناء/الشراء للأصل.</summary>
    public DateTimeOffset? AcquisitionDate { get; set; }

    /// <summary>العمر الافتراضي المقدر بالسنوات.</summary>
    public int? UsefulLifeYears { get; set; }

    /// <summary>القسم البلدي صاحب الأصل الأصلي (للأصول متعددة الأغراض).</summary>
    public string? OwningDepartment { get; set; }

    /// <summary>هل الأصل مخصص للطوارئ بالكامل أم أصل بلدي متعدد الأغراض يُستخدم أحياناً في الكوارث؟</summary>
    public bool IsDedicatedToDisaster { get; set; }

    /// <summary>حالة تآكل الأصل الحالية.</summary>
    public ResourceLifeCycleCondition WearCondition { get; set; } = ResourceLifeCycleCondition.Good;
}
