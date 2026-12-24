namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>عضو في فريق — ارتباط N:M بين المستخدمين والفرق بدور وفترة (docs/phase-0/07 ج4).</summary>
public sealed class TeamMember
{
    public Guid Id { get; set; }

    public Guid TeamId { get; set; }

    public Team Team { get; set; } = null!;

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    /// <summary>الدور داخل الفريق (قائد/منفّذ/فني…).</summary>
    public string? RoleInTeam { get; set; }

    public DateTimeOffset AssignedFrom { get; set; }

    /// <summary>نهاية الالتحاق — فارغ للاستمرار.</summary>
    public DateTimeOffset? AssignedTo { get; set; }
}
