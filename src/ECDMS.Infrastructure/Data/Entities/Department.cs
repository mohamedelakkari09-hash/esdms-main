namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>إدارة/قسم — شجرة إدارية قابلة للتهيئة تابعة لجهة (docs/phase-0/07).</summary>
public sealed class Department
{
    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    public Organization? Organization { get; set; }

    public string NameAr { get; set; } = string.Empty;

    /// <summary>الإدارة الأب — فارغ للمستوى الأعلى.</summary>
    public Guid? ParentId { get; set; }

    public Department? Parent { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public List<Department> Children { get; set; } = [];

    public List<User> Members { get; set; } = [];
}
