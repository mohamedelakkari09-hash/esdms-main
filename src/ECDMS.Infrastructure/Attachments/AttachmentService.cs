using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ECDMS.Application.Attachments;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Attachments;

/// <summary>
/// تنفيذ خدمة المرفقات خلف <c>attachment.upload</c>/<c>attachment.delete</c> (T-15):
/// الحد الأقصى للحجم وأنواع MIME تُقرأ من <c>system_settings</c> وقت الرفع، والفحص
/// على المحتوى (Magic bytes) لا الامتداد — ملف <c>.exe</c> مُغيَّر اسمه يُرفض، وملف
/// PDF كبير يُقبل ضمن الحد. البصمة SHA-256 تُحسب من المحتوى نفسه، والتخزين على
/// القرص تحت جذر المرفقات مع مسار نسبي في القاعدة (لا مسارات مطلقة).
/// </summary>
public sealed class AttachmentService : IAttachmentService
{
    private const long FallbackMaxBytes = 10L * 1024 * 1024;
    private const long AbsoluteMinBytes = 1024;
    private const long AbsoluteMaxBytes = 200L * 1024 * 1024;
    private const int HeaderLength = 8;

    private static readonly string[] FallbackAllowedMimes =
    [
        "application/pdf",
        "image/jpeg",
        "image/png",
        "image/webp",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "text/plain",
    ];

    private static readonly Dictionary<string, string> ExtensionByMime = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = ".pdf",
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = ".docx",
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = ".xlsx",
        ["text/plain"] = ".txt",
    };

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;
    private readonly string _storageRoot;

    public AttachmentService(
        EcdmsDbContext dbContext,
        IPermissionService permissions,
        IAuditWriter audit,
        string storageRoot)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));

        if (string.IsNullOrWhiteSpace(storageRoot))
        {
            throw new ArgumentException("جذر تخزين المرفقات مطلوب.", nameof(storageRoot));
        }

        _storageRoot = storageRoot;
    }

    public async Task<AttachmentView> SaveAsync(
        Guid actorUserId,
        string ownerKind,
        Guid ownerId,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "attachment.upload", cancellationToken);

        var normalizedOwnerKind = NormalizeOwnerKind(ownerKind);
        await EnsureOwnerExistsAsync(normalizedOwnerKind, ownerId, cancellationToken);

        var safeFileName = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (safeFileName.Length == 0)
        {
            throw new DomainException("اسم الملف مطلوب.");
        }

        ArgumentNullException.ThrowIfNull(content);

        var (maxBytes, allowedMimes) = await ReadPolicyAsync(cancellationToken);

        // القراءة لحد الحجم + 1 بايت: ما يتجاوز الحد يُرفض قبل استهلاك ذاكرة أكبر.
        await using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        long total = 0;
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                var limitMb = maxBytes / 1024d / 1024d;
                throw new DomainException(
                    $"حجم الملف يتجاوز الحد الأقصى المسموح ({limitMb:0.#} ميجابايت من إعدادات النظام) — رُفض قبل الحفظ (T-15).");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        if (total == 0)
        {
            throw new DomainException("الملف فارغ — لا يُرفع مرفق بلا محتوى.");
        }

        var bytes = buffer.ToArray();

        // الفحص على المحتوى لا الامتداد (T-15): نوع مستنتج من Magic bytes.
        var detectedMime = DetectMimeType(bytes, safeFileName);
        if (detectedMime is null)
        {
            await WriteRejectionAuditAsync(
                actorUserId, normalizedOwnerKind, ownerId, safeFileName, bytes.Length, "نوع محتوى غير معروف", cancellationToken);
            throw new DomainException(
                "نوع محتوى الملف غير معروف أو غير مدعوم — الفحص على المحتوى (Magic bytes) لا على الامتداد (T-15).");
        }

        if (!allowedMimes.Contains(detectedMime))
        {
            await WriteRejectionAuditAsync(
                actorUserId, normalizedOwnerKind, ownerId, safeFileName, bytes.Length,
                $"نوع المحتوى غير مسموح: {detectedMime}", cancellationToken);
            throw new DomainException(
                $"نوع محتوى الملف «{detectedMime}» غير مسموح به — الأنواع المسموحة من إعدادات النظام (T-15).");
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        // التخزين باسم فريد لا باسم المستخدم (أسماء الملفات قد تحتوي مسارات أو تكراراً).
        var relativePath = Path.Combine(
            normalizedOwnerKind,
            DateTimeOffset.UtcNow.ToString("yyyy"),
            $"{Guid.NewGuid():N}{ExtensionByMime[detectedMime]}");
        var absolutePath = Path.Combine(_storageRoot, relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        await File.WriteAllBytesAsync(absolutePath, bytes, cancellationToken);

        var attachment = new Attachment
        {
            Id = Guid.NewGuid(),
            OwnerKind = normalizedOwnerKind,
            OwnerId = ownerId,
            FileName = safeFileName,
            StoredPath = relativePath,
            MimeType = detectedMime,
            SizeBytes = total,
            Sha256 = sha256,
            UploadedBy = actorUserId,
            ScanStatus = "Accepted",
            UploadedAt = DateTimeOffset.UtcNow,
        };
        _dbContext.Attachments.Add(attachment);

        await _audit.WriteAsync(new AuditEntry(
            "attachment.uploaded",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Attachment",
            attachment.Id.ToString(),
            null,
            JsonSerializer.Serialize(new
            {
                attachment.OwnerKind,
                OwnerId = ownerId.ToString(),
                attachment.FileName,
                attachment.MimeType,
                attachment.SizeBytes,
            }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(attachment, null);
    }

    public async Task<IReadOnlyList<AttachmentView>> ListAsync(
        Guid actorUserId,
        string ownerKind,
        Guid ownerId,
        CancellationToken cancellationToken = default)
    {
        var normalizedOwnerKind = NormalizeOwnerKind(ownerKind);
        await _permissions.EnsureAsync(actorUserId, ViewPermissionFor(normalizedOwnerKind), cancellationToken);

        var rows = await _dbContext.Attachments
            .AsNoTracking()
            .Where(a => a.OwnerKind == normalizedOwnerKind && a.OwnerId == ownerId)
            .OrderByDescending(a => a.UploadedAt)
            .Select(a => new { Attachment = a, Username = a.Uploader.Username })
            .ToListAsync(cancellationToken);

        return rows.Select(r => ToView(r.Attachment, r.Username)).ToList();
    }

    public async Task DeleteAsync(
        Guid actorUserId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "attachment.delete", cancellationToken);

        var attachment = await _dbContext.Attachments
            .FirstOrDefaultAsync(a => a.Id == attachmentId, cancellationToken)
            ?? throw new DomainException("المرفق غير موجود.");

        var absolutePath = Path.Combine(_storageRoot, attachment.StoredPath);
        if (File.Exists(absolutePath))
        {
            File.Delete(absolutePath);
        }

        _dbContext.Attachments.Remove(attachment);

        await _audit.WriteAsync(new AuditEntry(
            "attachment.deleted",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Attachment",
            attachment.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                attachment.OwnerKind,
                OwnerId = attachment.OwnerId.ToString(),
                attachment.FileName,
                attachment.MimeType,
                attachment.SizeBytes,
            }),
            null,
            "حذف مرفق من القرص والقاعدة"),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>سياسة الرفع الحالية من system_settings مع قيم افتراضية آمنة عند الغياب/الفساد.</summary>
    private async Task<(long MaxBytes, HashSet<string> AllowedMimes)> ReadPolicyAsync(
        CancellationToken cancellationToken)
    {
        var settings = await _dbContext.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "attachments.max_mb" || s.Key == "attachments.allowed_mime")
            .ToListAsync(cancellationToken);

        var maxBytes = FallbackMaxBytes;
        var maxRaw = settings.FirstOrDefault(s => s.Key == "attachments.max_mb")?.ValueJson;
        if (maxRaw is not null && int.TryParse(maxRaw.Trim('"'), out var maxMb) && maxMb > 0)
        {
            maxBytes = Math.Clamp((long)maxMb * 1024 * 1024, AbsoluteMinBytes, AbsoluteMaxBytes);
        }

        var allowed = new HashSet<string>(FallbackAllowedMimes, StringComparer.OrdinalIgnoreCase);
        var mimeRaw = settings.FirstOrDefault(s => s.Key == "attachments.allowed_mime")?.ValueJson;
        if (mimeRaw is not null)
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<List<string>>(mimeRaw);
                if (parsed is { Count: > 0 })
                {
                    allowed = new HashSet<string>(
                        parsed.Where(m => !string.IsNullOrWhiteSpace(m)),
                        StringComparer.OrdinalIgnoreCase);
                }
            }
            catch (JsonException)
            {
                // قيمة فاسدة = الكتالوج الافتراضي (لا رفض كل الرفع ولا قبول كل شيء).
            }
        }

        return (maxBytes, allowed);
    }

    /// <summary>
    /// استنتاج نوع MIME من Magic bytes — الامتداد وحده لا يُعتمد (T-15):
    /// تنفيذي مُغيَّر اسمه يُرفض هنا حتى لو كان امتداده .pdf.
    /// </summary>
    private static string? DetectMimeType(byte[] bytes, string fileName)
    {
        if (bytes.Length < 2)
        {
            return null;
        }

        // PDF: %PDF-
        if (bytes.Length >= 5 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44
            && bytes[3] == 0x46 && bytes[4] == 0x2D)
        {
            return "application/pdf";
        }

        // JPEG: FF D8 FF
        if (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return "image/jpeg";
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E
            && bytes[3] == 0x47 && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A
            && bytes[7] == 0x0A)
        {
            return "image/png";
        }

        // WEBP: "RIFF" .... "WEBP"
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46
            && bytes[3] == 0x46 && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42
            && bytes[11] == 0x50)
        {
            return "image/webp";
        }

        // ZIP (PK\x03\x04): DOCX/XLSX حسب محتوى الأرشيف — لا الامتداد.
        if (bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4B
            && bytes[2] == 0x03 && bytes[3] == 0x04)
        {
            return DetectZipMemberType(bytes);
        }

        // نص: لا Magic bytes قاطعة — يُقبل فقط إن كان الامتداد .txt والمحتوى نصي صالح
        // (بلا بايتات تحكم غير مطبوعة) — انحراف أقل من قبول أي ثنائي.
        if (LooksLikeText(bytes) && string.Equals(Path.GetExtension(fileName), ".txt", StringComparison.OrdinalIgnoreCase))
        {
            return "text/plain";
        }

        // تنفيذي Windows (MZ) أو ELF — مرفوض صراحة حتى لو غيّر المستخدم الامتداد.
        return null;
    }

    /// <summary>يفرّق DOCX عن XLSX عن ZIP عام بمحتوى الأرشيف نفسه.</summary>
    private static string? DetectZipMemberType(byte[] bytes)
    {
        try
        {
            using var zip = ZipArchive(new MemoryStream(bytes));
            if (zip.Entries.Any(e => e.FullName.StartsWith("word/", StringComparison.OrdinalIgnoreCase)))
            {
                return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
            }

            if (zip.Entries.Any(e => e.FullName.StartsWith("xl/", StringComparison.OrdinalIgnoreCase)))
            {
                return "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            }
        }
        catch (InvalidDataException)
        {
            // ZIP تالف = محتوى غير معروف.
        }

        return null;
    }

    private static ZipArchive ZipArchive(Stream stream) => new(stream, ZipArchiveMode.Read);

    private static bool LooksLikeText(byte[] bytes)
    {
        var probe = bytes.AsSpan(0, Math.Min(bytes.Length, 4096));
        foreach (var b in probe)
        {
            if (b == 0)
            {
                return false;
            }

            if (b < 0x09 || (b > 0x0D && b < 0x20))
            {
                return false;
            }
        }

        return true;
    }

    private static string NormalizeOwnerKind(string ownerKind)
    {
        var normalized = (ownerKind ?? string.Empty).Trim().ToLowerInvariant();
        return normalized switch
        {
            Attachment.OwnerReport or Attachment.OwnerIncident or Attachment.OwnerDamage
                or Attachment.OwnerTask or Attachment.OwnerCoordination => normalized,
            _ => throw new DomainException(
                $"نوع مالك المرفق «{ownerKind}» غير مدعوم — الأنواع: بلاغ/حادث/ضرر/مهمة/تنسيق."),
        };
    }

    /// <summary>المالك يجب أن يكون موجوداً — لا مرفق يتيمّ لسجل غير موجود.</summary>
    private async Task EnsureOwnerExistsAsync(string ownerKind, Guid ownerId, CancellationToken cancellationToken)
    {
        var exists = ownerKind switch
        {
            Attachment.OwnerReport => await _dbContext.Reports.AnyAsync(r => r.Id == ownerId, cancellationToken),
            Attachment.OwnerIncident => await _dbContext.Incidents.AnyAsync(i => i.Id == ownerId, cancellationToken),
            Attachment.OwnerDamage => await _dbContext.DamageAssessments.AnyAsync(d => d.Id == ownerId, cancellationToken),
            Attachment.OwnerTask => await _dbContext.Tasks.AnyAsync(t => t.Id == ownerId, cancellationToken),
            Attachment.OwnerCoordination => await _dbContext.CoordinationRequests.AnyAsync(c => c.Id == ownerId, cancellationToken),
            _ => false,
        };

        if (!exists)
        {
            throw new DomainException("المالك المحدد للمرفق غير موجود — لا يُرفع مرفق لسجل غير موجود.");
        }
    }

    /// <summary>صلاحية العرض لكل نوع مالك — القراءة أخف من الكتابة (نفس نهج phase-2).</summary>
    private static string ViewPermissionFor(string ownerKind) => ownerKind switch
    {
        Attachment.OwnerReport => "report.view_all",
        Attachment.OwnerIncident => "incident.view",
        Attachment.OwnerDamage => "damage.record",
        Attachment.OwnerTask => "task.create",
        Attachment.OwnerCoordination => "liaison.view",
        _ => "attachment.upload",
    };

    private async Task WriteRejectionAuditAsync(
        Guid actorUserId,
        string ownerKind,
        Guid ownerId,
        string fileName,
        long sizeBytes,
        string reason,
        CancellationToken cancellationToken)
    {
        await _audit.WriteAsync(new AuditEntry(
            "attachment.rejected",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Attachment",
            null,
            null,
            JsonSerializer.Serialize(new { OwnerKind = ownerKind, OwnerId = ownerId.ToString(), FileName = fileName, SizeBytes = sizeBytes }),
            reason),
            cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static AttachmentView ToView(Attachment attachment, string? username) =>
        new(
            attachment.Id,
            attachment.OwnerKind,
            attachment.OwnerId,
            attachment.FileName,
            attachment.MimeType,
            attachment.SizeBytes,
            attachment.Sha256,
            attachment.ScanStatus,
            attachment.RejectReason,
            attachment.UploadedAt,
            username);
}
