namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// صلاحية — كتالوج ثابت بصيغة <c>module.action</c> (docs/phase-0/08 قسم ب؛ 55 صلاحية).
/// لا تُحذف ولا تُعدَّل بأكوادها بعد التهيئة.
/// </summary>
public sealed class PermissionRecord
{
    public Guid Id { get; set; }

    /// <summary>الكود الفريد <c>module.action</c> — مرجع الفحص في كل خدمة.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public List<RolePermissionGrant> RolePermissions { get; set; } = [];
}
