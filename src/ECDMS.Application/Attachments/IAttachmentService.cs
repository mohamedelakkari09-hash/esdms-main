namespace ECDMS.Application.Attachments;

/// <summary>
/// عقد خدمة المرفقات (docs/phase-0/09 T-15 و07 ج5): الملف يُفحص بمحتواه
/// (Magic bytes) وحجمه قبل القبول — الامتداد وحده لا يُعتمد أبداً — ويُخزَّن على
/// القرص مع بصمة SHA-256 وصف في <c>attachments</c>. الحد الأقصى وأنواع MIME
/// تُقرأ من <c>system_settings</c> وقت الرفع لا من أرقام في الكود.
/// الرفع خلف <c>attachment.upload</c> والحذف خلف <c>attachment.delete</c>؛
/// والمالك (بلاغ/حادث/ضرر/مهمة/تنسيق) يجب أن يكون موجوداً قبل القبول.
/// </summary>
public interface IAttachmentService
{
    /// <summary>
    /// حفظ مرفق جديد من محتوى البايتات: فحص الحجم والمحتوى (Magic bytes) ثم
    /// التخزين على القرص وتسجيل الصفة — رفض برسالة عربية عند أي شرط.
    /// </summary>
    Task<AttachmentView> SaveAsync(
        Guid actorUserId,
        string ownerKind,
        Guid ownerId,
        string fileName,
        Stream content,
        CancellationToken cancellationToken = default);

    /// <summary>مرفقات مالك واحد (الأحدث أولاً) — خلف صلاحية عرض المالك.</summary>
    Task<IReadOnlyList<AttachmentView>> ListAsync(
        Guid actorUserId,
        string ownerKind,
        Guid ownerId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// حذف مرفق من القرص والقاعدة (خلف <c>attachment.delete</c>) بقيد تدقيق —
    /// المرفق ليس سجلاً موثّقاً لا يُحذف مثل جداول المجال؛ حذفه إجراء إداري موثّق.
    /// </summary>
    Task DeleteAsync(
        Guid actorUserId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);
}

/// <summary>صورة مرفق للعرض — النوع المستنتج والحجم والبصمة ونتيجة الفحص.</summary>
public sealed record AttachmentView(
    Guid Id,
    string OwnerKind,
    Guid OwnerId,
    string FileName,
    string MimeType,
    long SizeBytes,
    string Sha256,
    string ScanStatus,
    string? RejectReason,
    DateTimeOffset UploadedAt,
    string? UploadedByUsername);
