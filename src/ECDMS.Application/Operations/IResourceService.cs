using ECDMS.Domain.Enums;

namespace ECDMS.Application.Operations;

/// <summary>
/// عقد إدارة الموارد (docs/phase-0/07 ج4 و04 T-07/T-08): مخزون كمّي متاح؛ التخصيص
/// يخصم من المتاح داخل معاملة بقفل صف — التخصيص الزائد يُرفض، والمتزامن: واحدة تنجح
/// والثانية تُرفض برسالة واضحة. المورد الخارجي لا يُخصَّص (يُطلب دعمه عبر التنسيق).
/// الاسترجاع يعيد الكمية ويوثّق الوقت.
/// </summary>
public interface IResourceService
{
    /// <summary>كل الموارد غير المؤرشفة مع رصيدها المتاح — يتطلب <c>resource.view</c>.</summary>
    Task<IReadOnlyList<ResourceView>> ListAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>إضافة مورد أو تعديل رصيده الإجمالي (resource.manage) — الكود الفريد شرط.</summary>
    Task<ResourceView> ManageAsync(
        Guid actorUserId,
        string code,
        string nameAr,
        ResourceKind kind,
        int quantityTotal,
        ResourceOwnerKind ownerKind,
        string? storageLocation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// إضافة مورد أو تعديله مع حقول دورة حياة الأصل (resource.manage) — V2 المرحلة الأولى:
    /// تاريخ الاقتناء، العمر الافتراضي، القسم المالك، الغرض المخصص/متعدد الأغراض، حالة التآكل.
    /// القيم الفارغة تعني «لا تغيير» على الحقل القائم (upsert انتقائي).
    /// </summary>
    Task<ResourceView> ManageAsync(
        Guid actorUserId,
        string code,
        string nameAr,
        ResourceKind kind,
        int quantityTotal,
        ResourceOwnerKind ownerKind,
        string? storageLocation,
        DateTimeOffset? acquisitionDate,
        int? usefulLifeYears,
        string? owningDepartment,
        bool? isDedicatedToDisaster,
        ResourceLifeCycleCondition? wearCondition,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// تخصيص كمية من مورد لمهمة (resource.allocate) — داخل معاملة بقفل صف: الكمية تتجاوز
    /// المتاح = رفض (T-07)، والمزامنان: واحدة تنجح والثانية تُرفض (T-08)، والمورد الخارجي = رفض.
    /// </summary>
    Task<ResourceAllocationView> AllocateAsync(
        Guid actorUserId,
        Guid resourceId,
        Guid taskId,
        int quantity,
        CancellationToken cancellationToken = default);

    /// <summary>استرجاع تخصيص ساري (resource.release) — يعيد الكمية للمتاح ويوثّق الوقت.</summary>
    Task<ResourceView> ReleaseAsync(
        Guid actorUserId,
        Guid allocationId,
        CancellationToken cancellationToken = default);

    /// <summary>تخصيصات مورد واحد عبر كل المهام (الساري أولاً) — قراءة خلف <c>resource.view</c>.</summary>
    Task<IReadOnlyList<ResourceAllocationView>> ListForResourceAsync(
        Guid actorUserId,
        Guid resourceId,
        CancellationToken cancellationToken = default);

    /// <summary>تخصيصات مهمة واحدة (الساري أولاً) — قراءة خلف <c>resource.view</c>.</summary>
    Task<IReadOnlyList<ResourceAllocationView>> ListForTaskAsync(
        Guid actorUserId,
        Guid taskId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// استيراد جماعي للمخزون الأولي من محتوى CSV (V2 المرحلة الأولى) — يُدخل جميع أصول
    /// البلدية دفعة واحدة خلف <c>resource.manage</c>. الأعمدة بترتيب:
    /// <c>Code, NameAr, Kind, QuantityTotal, OwnerKind, StorageLocation, AcquisitionDate,
    /// UsefulLifeYears, OwningDepartment, IsDedicatedToDisaster, WearCondition</c> —
    /// الصف الأول يُتجاهل إن كان ترويسة. الكود الموجود مسبقاً يُحدَّث (upsert)، والصفوف
    /// المعطوبة تُسجَّل أخطاؤها دون إسقاط بقية الدفعة.
    /// </summary>
    Task<ResourceBulkImportResult> BulkImportAsync(
        Guid actorUserId,
        string csvContent,
        CancellationToken cancellationToken = default);
}

/// <summary>صورة مورد للعرض — الرصيد الإجمالي والمتاح والمِلكية وحقول دورة حياة الأصل (V2).</summary>
public sealed record ResourceView(
    Guid Id,
    string Code,
    string NameAr,
    ResourceKind Kind,
    int QuantityTotal,
    int QuantityAvailable,
    ResourceOwnerKind OwnerKind,
    string? StorageLocation,
    DateTimeOffset? AcquisitionDate = null,
    int? UsefulLifeYears = null,
    string? OwningDepartment = null,
    bool IsDedicatedToDisaster = false,
    ResourceLifeCycleCondition WearCondition = ResourceLifeCycleCondition.Good);

/// <summary>صورة تخصيص للعرض — المورد والمهمة والكمية وحالة السريان.</summary>
public sealed record ResourceAllocationView(
    Guid Id,
    Guid ResourceId,
    string ResourceCode,
    string ResourceName,
    Guid TaskId,
    int Quantity,
    DateTimeOffset AllocatedAt,
    bool IsReturned);

/// <summary>نتيجة استيراد جماعي للموارد.</summary>
public sealed record ResourceBulkImportResult(
    int ImportedCount,
    int SkippedCount,
    int FailedCount,
    IReadOnlyList<string> Errors);

/// <summary>صف بيانات مورد واحد للاستيراد من CSV/V2.</summary>
public sealed record ResourceImportRow(
    string Code,
    string NameAr,
    ResourceKind Kind,
    int QuantityTotal,
    ResourceOwnerKind OwnerKind,
    string? StorageLocation,
    DateTimeOffset? AcquisitionDate,
    int? UsefulLifeYears,
    string? OwningDepartment,
    bool IsDedicatedToDisaster,
    ResourceLifeCycleCondition WearCondition);
