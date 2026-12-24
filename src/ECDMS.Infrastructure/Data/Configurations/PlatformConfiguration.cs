using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data.Configurations;

/// <summary>
/// تكوينات منصة المرحلة السادسة: الإشعارات داخل التطبيق (D-09) والمرفقات (T-15)
/// وإعدادات التشغيل — كما في docs/phase-0/07 ج5. جداول قابلة للتحرير عدا ما
/// يقيده الجدول نفسه؛ الإشعار يُقرأ ويُمسح، والمرفق يُرفع ولا يُعدَّل محتواه
/// (بصمة SHA-256 توثّقه)، والإعداد يُعدَّل بقيد التدقيق عبر شاشة الإعدادات.
/// </summary>
internal static class PlatformConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureNotifications(modelBuilder);
        ConfigureAttachments(modelBuilder);
        ConfigureSystemSettings(modelBuilder);
    }

    private static void ConfigureNotifications(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(n => n.Id);
            entity.Property(n => n.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(n => n.Type).HasMaxLength(64).IsRequired();
            entity.Property(n => n.Title).HasMaxLength(300).IsRequired();
            entity.Property(n => n.Body).HasMaxLength(4000);

            // دليل صندوق المستخدم: غير المقروء أولاً ثم الأحدث (شاشة الإشعارات).
            entity.HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
            entity.HasIndex(n => n.IncidentId);
            entity.HasIndex(n => n.TaskId);

            // المستقبِل: حذف جسدي للمستخدم يزيل صندوقه (جلساته تفعل كذلك).
            entity.HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            // الحادث/المهمة: حذف نادر (تنظيف تجريبي) لا يترك إشعاراً يتيمّاً.
            entity.HasOne(n => n.Incident)
                .WithMany()
                .HasForeignKey(n => n.IncidentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(n => n.Task)
                .WithMany()
                .HasForeignKey(n => n.TaskId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureAttachments(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Attachment>(entity =>
        {
            entity.ToTable("attachments");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(a => a.OwnerKind).HasMaxLength(32).IsRequired();
            entity.Property(a => a.FileName).HasMaxLength(260).IsRequired();
            entity.Property(a => a.StoredPath).HasMaxLength(500).IsRequired();
            entity.Property(a => a.MimeType).HasMaxLength(128).IsRequired();
            entity.Property(a => a.Sha256).HasMaxLength(64).IsRequired();
            entity.Property(a => a.ScanStatus).HasMaxLength(16).IsRequired();
            entity.Property(a => a.RejectReason).HasMaxLength(500);

            // البحث بمالك المرفقات (owner_kind + owner_id) — دليل 07 ج5.
            entity.HasIndex(a => new { a.OwnerKind, a.OwnerId });
            entity.HasIndex(a => a.Sha256);
            entity.HasIndex(a => a.UploadedBy);

            // الرافع: Restrict كبقية «من فعلها» (T-15/التدقيق) — حذف مستخدم رفع
            // دليلاً ميدانياً يُمنع بدل أن يترك الملف بلا أثر لمن رفعه.
            entity.HasOne(a => a.Uploader)
                .WithMany()
                .HasForeignKey(a => a.UploadedBy)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureSystemSettings(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SystemSetting>(entity =>
        {
            entity.ToTable("system_settings");
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Id).HasDefaultValueSql("gen_random_uuid()");
            entity.Property(s => s.Key).HasMaxLength(100).IsRequired();
            entity.Property(s => s.ValueJson).HasColumnType("jsonb").IsRequired();
            entity.Property(s => s.DescriptionAr).HasMaxLength(500);

            entity.HasIndex(s => s.Key).IsUnique();
        });
    }
}
