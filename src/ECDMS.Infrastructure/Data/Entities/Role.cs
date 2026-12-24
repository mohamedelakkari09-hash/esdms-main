namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>دور — الأعشرة أولية قابلة للتهيئة (docs/phase-0/08، قرار D-01).</summary>
public sealed class Role
{
    public Guid Id { get; set; }

    /// <summary>كود ثابت بالإنجليزية مثل <c>sys_admin</c> — فريد.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    /// <summary>دور مُركَّب في النظام: لا يُحذف ويُحمى من التعديل غير المصرّح.</summary>
    public bool IsSystem { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public List<RolePermissionGrant> RolePermissions { get; set; } = [];

    public List<UserRole> UserRoles { get; set; } = [];
}
