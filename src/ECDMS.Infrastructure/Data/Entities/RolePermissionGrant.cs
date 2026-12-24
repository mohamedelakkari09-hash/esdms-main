namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>ارتباط دور بصلاحية — يُعبّأ من مصفوفة docs/phase-0/08 قسم ج عند التهيئة.</summary>
public sealed class RolePermissionGrant
{
    public Guid RoleId { get; set; }

    public Role? Role { get; set; }

    public Guid PermissionId { get; set; }

    public PermissionRecord Permission { get; set; } = null!;

    /// <summary>تاريخ المنح — يُسجَّل لكل تعديل مصفوفة (تُدار من شاشة الأدوار).</summary>
    public DateTimeOffset GrantedAt { get; set; }
}
