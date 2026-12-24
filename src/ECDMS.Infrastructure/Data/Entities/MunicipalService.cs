using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// خدمة بلدية — docs/phase-0/07 (ج5): كود فريد واسم وتصنيف ومالك؛ الخارجية تُنسَّق معها
/// عبر طلب تنسيق لا عبر إدارة الخدمة. جدول مرجعي قابل للتهيئة (بذر إضافة الناقص).
/// </summary>
public sealed class MunicipalService
{
    public Guid Id { get; set; }

    /// <summary>كود فريد مثل <c>SVC-ROADS-01</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public ServiceCategory Category { get; set; } = ServiceCategory.Other;

    public Guid? DepartmentId { get; set; }

    public Department? Department { get; set; }

    public ResourceOwnerKind OwnerKind { get; set; } = ResourceOwnerKind.Internal;

    /// <summary>الجهة الخارجية المالكة — يملأ مع دليل الجهات في مرحلة التنسيق.</summary>
    public Guid? ExternalOrgId { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public List<ServiceDisruption> Disruptions { get; set; } = [];
}
