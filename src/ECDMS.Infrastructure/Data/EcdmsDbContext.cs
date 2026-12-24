using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// سياق قاعدة البيانات — PostgreSQL عبر EF Core 10 مع تسمية snake_case
/// (docs/phase-0/07: أسماء الجداول بصيغة جمع، مفاتيح uuid افتراضية gen_random_uuid()).
/// يُفرض على مستوى التطبيق أن جدول audit_logs إضافة فقط (append-only).
/// </summary>
public sealed class EcdmsDbContext : DbContext
{
    public EcdmsDbContext(DbContextOptions<EcdmsDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<PermissionRecord> Permissions => Set<PermissionRecord>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermissionGrant> RolePermissions => Set<RolePermissionGrant>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<ReferenceData> ReferenceData => Set<ReferenceData>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<IncidentReport> Reports => Set<IncidentReport>();

    public DbSet<ReportIncident> ReportIncidents => Set<ReportIncident>();

    public DbSet<IncidentType> IncidentTypes => Set<IncidentType>();

    public DbSet<Incident> Incidents => Set<Incident>();

    public DbSet<IncidentStatusHistory> IncidentStatusHistory => Set<IncidentStatusHistory>();

    public DbSet<StatusTransitionRule> StatusTransitionRules => Set<StatusTransitionRule>();

    public DbSet<RiskCriterion> RiskCriteria => Set<RiskCriterion>();

    public DbSet<RiskAssessment> RiskAssessments => Set<RiskAssessment>();

    public DbSet<Team> Teams => Set<Team>();

    public DbSet<TeamMember> TeamMembers => Set<TeamMember>();

    public DbSet<Resource> Resources => Set<Resource>();

    public DbSet<ResourceAllocation> ResourceAllocations => Set<ResourceAllocation>();

    public DbSet<AssetMaintenance> AssetMaintenances => Set<AssetMaintenance>();

    public DbSet<WorkTask> Tasks => Set<WorkTask>();

    public DbSet<TaskHistory> TaskHistory => Set<TaskHistory>();

    public DbSet<DamageAssessment> DamageAssessments => Set<DamageAssessment>();

    public DbSet<MunicipalService> MunicipalServices => Set<MunicipalService>();

    public DbSet<ServiceDisruption> ServiceDisruptions => Set<ServiceDisruption>();

    public DbSet<ExternalCoordinationRequest> CoordinationRequests => Set<ExternalCoordinationRequest>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<Attachment> Attachments => Set<Attachment>();

    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        Configurations.IdentityConfiguration.Configure(modelBuilder);
        Configurations.ReferenceAndAuditConfiguration.Configure(modelBuilder);
        Configurations.DomainConfiguration.Configure(modelBuilder);
        Configurations.OperationsConfiguration.Configure(modelBuilder);
        Configurations.PlatformConfiguration.Configure(modelBuilder);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditLogAppendOnly();
        EnsureStatusHistoryAppendOnly();
        EnsureTaskHistoryAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAuditLogAppendOnly();
        EnsureStatusHistoryAppendOnly();
        EnsureTaskHistoryAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// سجل التدقيق لا يقبل تعديلاً ولا حذفاً — خرق يُرفع كاستثناء منطقي بدل صمت مُخادع
    /// (الفرض النهائي بصلاحية قاعدة منفصلة في الإنتاج — وثيقة التشغيل).
    /// سلوك مقصود وصاخب: القيد المُخالف يبقى في المتعقّب، فيُرفض كل حفظ لاحق على السياق نفسه
    /// حتى يُفرَّغ المتعقّب (<c>ChangeTracker.Clear</c>) أو يُتخلّص من السياق — لا يُسقط الخرق صامتاً.
    /// </summary>
    private void EnsureAuditLogAppendOnly()
    {
        var violation = ChangeTracker.Entries<AuditLog>()
            .FirstOrDefault(e => e.State is EntityState.Modified or EntityState.Deleted);

        if (violation is not null)
        {
            throw new DomainException(
                "سجل التدقيق إضافة فقط: يُمنع تعديل أو حذف أي قيد فيه (append-only).");
        }
    }

    /// <summary>
    /// سجل انتقالات الحادث إضافة فقط أيضاً (قاعدة R-04 في docs/phase-0/04):
    /// نفس السلوك الصاخب المقصود لـaudit_logs — القيد المُخالف يبقى في المتعقّب
    /// فيُرفض كل حفظ لاحق على السياق نفسه حتى يُفرَّغ المتعقّب.
    /// </summary>
    private void EnsureStatusHistoryAppendOnly()
    {
        var violation = ChangeTracker.Entries<IncidentStatusHistory>()
            .FirstOrDefault(e => e.State is EntityState.Modified or EntityState.Deleted);

        if (violation is not null)
        {
            throw new DomainException(
                "سجل انتقالات الحادث إضافة فقط: يُمنع تعديل أو حذف أي قيد فيه (R-04).");
        }
    }

    /// <summary>
    /// سجل انتقالات المهمة إضافة فقط أيضاً (المرحلة الرابعة): نفس السلوك الصاخب
    /// المقصود لسجلات الحادث والتدقيق — القيد المُخالف يبقى في المتعقّب فيُرفض كل
    /// حفظ لاحق على السياق نفسه حتى يُفرَّغ المتعقّب.
    /// </summary>
    private void EnsureTaskHistoryAppendOnly()
    {
        var violation = ChangeTracker.Entries<TaskHistory>()
            .FirstOrDefault(e => e.State is EntityState.Modified or EntityState.Deleted);

        if (violation is not null)
        {
            throw new DomainException(
                "سجل انتقالات المهمة إضافة فقط: يُمنع تعديل أو حذف أي قيد فيه.");
        }
    }
}
