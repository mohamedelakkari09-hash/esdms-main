using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data.Configurations;

/// <summary>تكوينات جدولي القوائم المرجعية وسجل التدقيق (append-only) — docs/phase-0/07.</summary>
internal static class ReferenceAndAuditConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ReferenceData>(entity =>
        {
            entity.ToTable("reference_data");
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(r => r.Rtype).HasMaxLength(64).IsRequired();
            entity.Property(r => r.Code).HasMaxLength(64).IsRequired();
            entity.Property(r => r.NameAr).HasMaxLength(200).IsRequired();
            entity.Property(r => r.NameEn).HasMaxLength(200);
            entity.Property(r => r.Extra).HasColumnType("jsonb");

            // فهرس مركب: الكود فريد داخل نوع القائمة.
            entity.HasIndex(r => new { r.Rtype, r.Code }).IsUnique();
            entity.HasIndex(r => new { r.Rtype, r.IsActive, r.Sort });
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(a => a.Action).HasMaxLength(120).IsRequired();
            entity.Property(a => a.EntityType).HasMaxLength(120);
            entity.Property(a => a.EntityId).HasMaxLength(64);
            entity.Property(a => a.Username).HasMaxLength(64);
            entity.Property(a => a.Before).HasColumnType("jsonb");
            entity.Property(a => a.After).HasColumnType("jsonb");
            entity.Property(a => a.IpAddress).HasMaxLength(64);
            entity.Property(a => a.AppVersion).HasMaxLength(40);

            // فهارس التدقيق المطلوبة في الوثيقة.
            entity.HasIndex(a => new { a.EntityType, a.EntityId });
            entity.HasIndex(a => a.At).IsDescending(true);
            entity.HasIndex(a => new { a.UserId, a.At }).IsDescending(false, true);
        });
    }
}
