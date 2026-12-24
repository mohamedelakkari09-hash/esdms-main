namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>ارتباط مستخدم بدور — مع تاريخ الإسناد للتدقيق.</summary>
public sealed class UserRole
{
    public Guid UserId { get; set; }

    public User? User { get; set; }

    public Guid RoleId { get; set; }

    public Role? Role { get; set; }

    public DateTimeOffset AssignedAt { get; set; }

    public Guid? AssignedBy { get; set; }
}
