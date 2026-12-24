namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>نوع الجهة — البلدية واحدة والباقي جهات خارجية (دليل الجهات).</summary>
public enum OrganizationType
{
    Municipality,
    External,
}

/// <summary>الجهة — بلدية واحدة + جهات خارجية في دليل التنسيق (docs/phase-0/07).</summary>
public sealed class Organization
{
    public Guid Id { get; set; }

    public string NameAr { get; set; } = string.Empty;

    public OrganizationType Type { get; set; }

    /// <summary>بيانات اتصال عامة (هاتف/عنوان/بريد) — نص قابل للتوسعة.</summary>
    public string? ContactInfo { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }

    public List<Department> Departments { get; set; } = [];
}
