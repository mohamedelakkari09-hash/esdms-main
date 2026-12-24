using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data.Configurations;

/// <summary>
/// تكوينات مخطط العمليات (المرحلة الرابعة) — الفرق والموارد والمهام والأضرار والخدمات
/// والتنسيق كما في docs/phase-0/07 أ2 وج4–5 مع فهارس 07 د (المهام/الأضرار/الخدمات
/// والتخصيصات النشطة بفهرس جزئي).
/// </summary>
internal static class OperationsConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureTeams(modelBuilder);
        ConfigureResources(modelBuilder);
        ConfigureTasks(modelBuilder);
        ConfigureDamages(modelBuilder);
        ConfigureServices(modelBuilder);
        ConfigureCoordination(modelBuilder);
    }

    private static void ConfigureTeams(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Team>(entity =>
        {
            entity.ToTable("teams");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(t => t.Code).HasMaxLength(64).IsRequired();
            entity.Property(t => t.NameAr).HasMaxLength(200).IsRequired();
            entity.Property(t => t.Specialty).HasMaxLength(200);
            entity.Property(t => t.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(t => t.CurrentLat).HasPrecision(9, 6);
            entity.Property(t => t.CurrentLon).HasPrecision(9, 6);
            entity.Property(t => t.LocationSource).HasMaxLength(64);

            entity.HasIndex(t => t.Code).IsUnique();
            entity.HasIndex(t => t.Status);
            entity.HasIndex(t => t.DepartmentId);

            entity.HasOne(t => t.Department)
                .WithMany()
                .HasForeignKey(t => t.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TeamMember>(entity =>
        {
            entity.ToTable("team_members");
            entity.HasKey(m => m.Id);
            entity.Property(m => m.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(m => m.RoleInTeam).HasMaxLength(100);

            // عضوية مستخدم واحد في الفريق نفسه مرة واحدة نشطة.
            entity.HasIndex(m => new { m.TeamId, m.UserId }).IsUnique();
            entity.HasIndex(m => m.UserId);

            entity.HasOne(m => m.Team)
                .WithMany(t => t.Members)
                .HasForeignKey(m => m.TeamId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(m => m.User)
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureResources(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Resource>(entity =>
        {
            entity.ToTable("resources");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(r => r.Code).HasMaxLength(64).IsRequired();
            entity.Property(r => r.NameAr).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Kind)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(r => r.OwnerKind)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(r => r.StorageLocation).HasMaxLength(200);

            entity.HasIndex(r => r.Code).IsUnique();
            entity.HasIndex(r => r.Kind);

            // حماية مخزون على مستوى القاعدة: المتاح بين الصفر والإجمالي (مع معاملة الخدمة T-07/T-08).
            entity.ToTable(t => t.HasCheckConstraint(
                "ck_resources_quantity_available",
                "quantity_available >= 0 AND quantity_available <= quantity_total"));
        });

        modelBuilder.Entity<ResourceAllocation>(entity =>
        {
            entity.ToTable("resource_allocations");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).HasDefaultValueSql("gen_random_uuid()");

            entity.HasIndex(a => a.TaskId);
            entity.HasIndex(a => new { a.ResourceId, a.ReturnedAt });

            // فهرس جزئي للتخصيصات النشطة كما في 07 د (المورد المحجوز لا يُعدّ مرتين).
            entity.HasIndex(a => a.ResourceId)
                .HasFilter("returned_at IS NULL");

            entity.HasOne(a => a.Resource)
                .WithMany(r => r.Allocations)
                .HasForeignKey(a => a.ResourceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(a => a.Task)
                .WithMany(t => t.ResourceAllocations)
                .HasForeignKey(a => a.TaskId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.ToTable(t => t.HasCheckConstraint(
                "ck_resource_allocations_quantity",
                "quantity > 0"));
        });
    }

    private static void ConfigureTasks(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WorkTask>(entity =>
        {
            entity.ToTable("tasks");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(t => t.ReferenceNo).HasMaxLength(32).IsRequired();
            entity.Property(t => t.Title).HasMaxLength(300).IsRequired();
            entity.Property(t => t.Description).HasMaxLength(4000);
            entity.Property(t => t.Priority)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(t => t.Status)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(t => t.Requirements).HasMaxLength(4000);
            entity.Property(t => t.CompletionReport).HasMaxLength(4000);
            entity.Property(t => t.DelayReason).HasMaxLength(2000);

            entity.HasIndex(t => t.ReferenceNo).IsUnique();
            // فهارس 07 د: (status, due_at) للتنبيهات + الحادث + (assignee_id, status).
            entity.HasIndex(t => new { t.Status, t.DueAt });
            entity.HasIndex(t => t.IncidentId);
            entity.HasIndex(t => new { t.AssigneeId, t.Status });
            entity.HasIndex(t => t.TeamId);

            entity.HasOne(t => t.Incident)
                .WithMany()
                .HasForeignKey(t => t.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(t => t.Team)
                .WithMany()
                .HasForeignKey(t => t.TeamId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(t => t.Assignee)
                .WithMany()
                .HasForeignKey(t => t.AssigneeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaskHistory>(entity =>
        {
            entity.ToTable("task_history");
            entity.HasKey(h => h.Id);
            entity.Property(h => h.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(h => h.FromStatus)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(h => h.ToStatus)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(h => h.ChangedByUsername).HasMaxLength(64);
            entity.Property(h => h.Reason).HasMaxLength(2000);

            entity.HasOne(h => h.Task)
                .WithMany(t => t.History)
                .HasForeignKey(h => h.TaskId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(h => h.TaskId);
            entity.HasIndex(h => h.ChangedAt);
        });
    }

    private static void ConfigureDamages(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DamageAssessment>(entity =>
        {
            entity.ToTable("damage_assessments");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(d => d.ReferenceNo).HasMaxLength(32).IsRequired();
            entity.Property(d => d.DamageType).HasMaxLength(200).IsRequired();
            entity.Property(d => d.LocationDesc).HasMaxLength(500);
            entity.Property(d => d.Lat).HasPrecision(9, 6);
            entity.Property(d => d.Lon).HasPrecision(9, 6);
            entity.Property(d => d.Severity)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(d => d.InspectionTeamId);
            entity.Property(d => d.TeamName).HasMaxLength(200);
            entity.Property(d => d.Description).HasMaxLength(4000).IsRequired();
            entity.Property(d => d.EstInitialCost).HasPrecision(14, 2);
            entity.Property(d => d.EstFinalCost).HasPrecision(14, 2);
            entity.Property(d => d.CostSource).HasMaxLength(200);
            entity.Property(d => d.RequiredAction).HasMaxLength(2000);
            entity.Property(d => d.RemediationStatus)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.HasIndex(d => d.ReferenceNo).IsUnique();
            // فهرس 07 د لسجل أضرار الحادث.
            entity.HasIndex(d => d.IncidentId);
            entity.HasIndex(d => d.InspectionTeamId);

            entity.HasOne(d => d.Incident)
                .WithMany()
                .HasForeignKey(d => d.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(d => d.InspectionTeam)
                .WithMany()
                .HasForeignKey(d => d.InspectionTeamId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.ToTable(t => t.HasCheckConstraint(
                "ck_damage_assessments_costs",
                "est_initial_cost IS NULL OR est_initial_cost >= 0"));
        });
    }

    private static void ConfigureServices(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MunicipalService>(entity =>
        {
            entity.ToTable("municipal_services");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(s => s.Code).HasMaxLength(64).IsRequired();
            entity.Property(s => s.NameAr).HasMaxLength(200).IsRequired();
            entity.Property(s => s.Category)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(s => s.OwnerKind)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.HasIndex(s => s.Code).IsUnique();
            entity.HasIndex(s => s.Category);

            entity.HasOne(s => s.Department)
                .WithMany()
                .HasForeignKey(s => s.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ServiceDisruption>(entity =>
        {
            entity.ToTable("service_disruptions");
            entity.HasKey(d => d.Id);
            entity.Property(d => d.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(d => d.ImpactScope).HasMaxLength(1000);
            entity.Property(d => d.ResponsibleUnit).HasMaxLength(200);
            entity.Property(d => d.PlannedAction).HasMaxLength(2000);
            entity.Property(d => d.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(d => d.Notes).HasMaxLength(4000);

            // فهرس 07 د: (service_id, status) + فهرس الحادث لفحص R-02 عند الإغلاق.
            entity.HasIndex(d => new { d.ServiceId, d.Status });
            entity.HasIndex(d => d.IncidentId);

            entity.HasOne(d => d.Service)
                .WithMany(s => s.Disruptions)
                .HasForeignKey(d => d.ServiceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(d => d.Incident)
                .WithMany()
                .HasForeignKey(d => d.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureCoordination(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ExternalCoordinationRequest>(entity =>
        {
            entity.ToTable("external_coordination_requests");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(r => r.ReferenceNo).HasMaxLength(32).IsRequired();
            entity.Property(r => r.SupportType).HasMaxLength(200).IsRequired();
            entity.Property(r => r.LetterNo).HasMaxLength(100);
            entity.Property(r => r.Status)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(r => r.ResponseNotes).HasMaxLength(4000);

            entity.HasIndex(r => r.ReferenceNo).IsUnique();
            entity.HasIndex(r => r.OrgId);
            entity.HasIndex(r => r.IncidentId);

            entity.HasOne(r => r.Org)
                .WithMany()
                .HasForeignKey(r => r.OrgId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Incident)
                .WithMany()
                .HasForeignKey(r => r.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
