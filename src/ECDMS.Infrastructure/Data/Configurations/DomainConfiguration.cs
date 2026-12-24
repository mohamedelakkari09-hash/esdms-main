using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data.Configurations;

/// <summary>
/// تكوينات مخطط دورة الحوادث (المرحلة الثالثة) — أسماء جداول الجمع وفهارس التفرّد
/// والقيود كما في docs/phase-0/07 أ2–3 وأ4 (الفهارس).
/// </summary>
internal static class DomainConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<IncidentType>(entity =>
        {
            entity.ToTable("incident_types");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(t => t.Code).HasMaxLength(64).IsRequired();
            entity.Property(t => t.NameAr).HasMaxLength(200).IsRequired();
            entity.Property(t => t.Category).HasMaxLength(32).IsRequired();
            entity.HasIndex(t => t.Code).IsUnique();

            entity.HasOne(t => t.Parent)
                .WithMany(t => t.Children)
                .HasForeignKey(t => t.ParentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(t => t.ParentId);
            entity.HasIndex(t => t.Category);
        });

        modelBuilder.Entity<IncidentReport>(entity =>
        {
            entity.ToTable("incident_reports");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(r => r.ReferenceNo).HasMaxLength(32).IsRequired();
            entity.Property(r => r.Channel).HasMaxLength(64).IsRequired();
            entity.Property(r => r.ReporterName).HasMaxLength(200);
            entity.Property(r => r.ReporterContact).HasMaxLength(200);
            entity.Property(r => r.Description).HasMaxLength(4000).IsRequired();
            entity.Property(r => r.Address).HasMaxLength(500);
            entity.Property(r => r.Lat).HasPrecision(9, 6);
            entity.Property(r => r.Lon).HasPrecision(9, 6);
            entity.Property(r => r.SourceKind).HasMaxLength(32).IsRequired();
            entity.Property(r => r.DecisionReason).HasMaxLength(2000);
            entity.Property(r => r.VerificationStatus)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.HasIndex(r => r.ReferenceNo).IsUnique();
            // دليل التحقق/الاستقبال حسب docs/phase-0/07 أ4.
            entity.HasIndex(r => new { r.VerificationStatus, r.ReceivedAt });

            entity.HasOne(r => r.IncidentType)
                .WithMany(t => t.Reports)
                .HasForeignKey(r => r.IncidentTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            // الرابط المُنكر في البلاغ (incident_id) — الرابط الكامل N:M في report_incidents.
            entity.HasOne(r => r.Incident)
                .WithMany()
                .HasForeignKey(r => r.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(r => r.IncidentTypeId);
        });

        modelBuilder.Entity<ReportIncident>(entity =>
        {
            entity.ToTable("report_incidents");
            entity.HasKey(x => new { x.ReportId, x.IncidentId });
            entity.Property(x => x.LinkKind).HasMaxLength(16).IsRequired();

            entity.HasOne(x => x.Report)
                .WithMany(r => r.ReportIncidents)
                .HasForeignKey(x => x.ReportId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Incident)
                .WithMany(i => i.ReportIncidents)
                .HasForeignKey(x => x.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(x => x.IncidentId);
        });

        modelBuilder.Entity<Incident>(entity =>
        {
            entity.ToTable("incidents");
            entity.HasKey(i => i.Id);
            entity.Property(i => i.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(i => i.ReferenceNo).HasMaxLength(32).IsRequired();
            entity.Property(i => i.Title).HasMaxLength(300).IsRequired();
            entity.Property(i => i.Description).HasMaxLength(8000).IsRequired();
            entity.Property(i => i.Address).HasMaxLength(500);
            entity.Property(i => i.Lat).HasPrecision(9, 6);
            entity.Property(i => i.Lon).HasPrecision(9, 6);
            entity.Property(i => i.GeoAreaJson).HasColumnType("jsonb");
            entity.Property(i => i.Severity)
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();
            entity.Property(i => i.Status)
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();
            entity.Property(i => i.CloseReason).HasMaxLength(2000);
            entity.Property(i => i.ReopenReason).HasMaxLength(2000);

            entity.HasIndex(i => i.ReferenceNo).IsUnique();
            // دليل الحالة/الخطورة/الوقت حسب docs/phase-0/07 أ4.
            entity.HasIndex(i => new { i.Status, i.Severity, i.CreatedAt });
            entity.HasIndex(i => i.IncidentTypeId);

            entity.HasOne(i => i.IncidentType)
                .WithMany(t => t.Incidents)
                .HasForeignKey(i => i.IncidentTypeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IncidentStatusHistory>(entity =>
        {
            entity.ToTable("incident_status_history");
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
            entity.Property(h => h.Notes).HasMaxLength(4000);

            entity.HasOne(h => h.Incident)
                .WithMany(i => i.StatusHistory)
                .HasForeignKey(h => h.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(h => h.IncidentId);
            entity.HasIndex(h => h.ChangedAt);
        });

        modelBuilder.Entity<StatusTransitionRule>(entity =>
        {
            entity.ToTable("status_transition_rules");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
            // القيمة الافتراضية "incident" حتى تُوسَم الصفوف القديمة في الترحيل توسيمة صحيحة.
            entity.Property(r => r.Subject).HasMaxLength(16).IsRequired().HasDefaultValue(StatusTransitionRule.IncidentSubject);
            entity.Property(r => r.FromStatus).HasMaxLength(32).IsRequired();
            entity.Property(r => r.ToStatus).HasMaxLength(32).IsRequired();
            entity.Property(r => r.RequiredPermission).HasMaxLength(64).IsRequired();
            entity.Property(r => r.RequiredChecksJson).HasColumnType("jsonb");

            // الفهرس الفريد مركّب بالsubject حتى تتعايش قواعد الحادث والمهام في جدول واحد (R-01).
            entity.HasIndex(r => new { r.Subject, r.FromStatus, r.ToStatus }).IsUnique();
        });

        modelBuilder.Entity<RiskCriterion>(entity =>
        {
            entity.ToTable("risk_criteria");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(c => c.Code).HasMaxLength(64).IsRequired();
            entity.Property(c => c.NameAr).HasMaxLength(200).IsRequired();
            entity.HasIndex(c => c.Code).IsUnique();
        });

        modelBuilder.Entity<RiskAssessment>(entity =>
        {
            entity.ToTable("risk_assessments");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(a => a.Kind).HasMaxLength(16).IsRequired();
            entity.Property(a => a.CriteriaScoresJson).HasColumnType("jsonb").IsRequired();
            entity.Property(a => a.ManualOverrideReason).HasMaxLength(2000);

            entity.HasOne(a => a.Incident)
                .WithMany(i => i.RiskAssessments)
                .HasForeignKey(a => a.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(a => a.IncidentId);
        });
    }
}
