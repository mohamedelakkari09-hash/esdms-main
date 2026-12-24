using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// فريق استجابة — docs/phase-0/07 (ج4): كود فريد واسم وتخصص وإدارة تابعة، وحالة إتاحة
/// تُحدَّث خلف <c>team.update_availability</c>؛ الموقع الحالي اختياري مع مصدره (GIS لاحقاً).
/// </summary>
public sealed class Team
{
    public Guid Id { get; set; }

    /// <summary>كود فريد مثل <c>T-01</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    /// <summary>التخصص (سلك/إسعاف/حريق…).</summary>
    public string? Specialty { get; set; }

    public Guid? DepartmentId { get; set; }

    public Department? Department { get; set; }

    public TeamStatus Status { get; set; } = TeamStatus.Available;

    public decimal? CurrentLat { get; set; }

    public decimal? CurrentLon { get; set; }

    /// <summary>مصدر الموقع الحالي (يدوي/GPS) — يُوثَّق مع GIS لاحقاً.</summary>
    public string? LocationSource { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public List<TeamMember> Members { get; set; } = [];
}
