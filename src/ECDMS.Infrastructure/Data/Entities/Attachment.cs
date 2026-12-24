namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// مرفق — docs/phase-0/07 (ج5): فحص نوع/حجم/محتوى قبل القبول (T-15).
/// الملف يُخزَّن على القرص ويسجَّل هنا مساره وبصمة SHA-256 ومحلّ فحص المحتوى
/// (Magic bytes) — امتداد الملف وحده لا يُعتمد أبداً.
/// لا مسح فيروسات في V1: <see cref="ScanStatus"/> يوثّق نتيجة فحص النوع والحجم فقط
/// ويبقى اسماً قابلاً للتوسّع عند إضافة ماسح لاحقاً.
/// </summary>
public sealed class Attachment
{
    /// <summary>مالك المرفق: بلاغ/حادث/ضرر/مهمة/تنسيق — نفس صيغة <c>owner_kind</c> في 07.</summary>
    public const string OwnerReport = "report";

    /// <summary>مرفق مرتبط بحادث.</summary>
    public const string OwnerIncident = "incident";

    /// <summary>مرفق مرتبط بضرر (صور قبل/بعد).</summary>
    public const string OwnerDamage = "damage";

    /// <summary>مرفق مرتبط بمهمة.</summary>
    public const string OwnerTask = "task";

    /// <summary>مرفق مرتبط بطلب تنسيق (رقم المخاطبة ماسورة مرفقة).</summary>
    public const string OwnerCoordination = "coordination";

    public Guid Id { get; set; }

    /// <summary>نوع المالك (<see cref="OwnerReport"/> و<see cref="OwnerIncident"/> …).</summary>
    public string OwnerKind { get; set; } = string.Empty;

    /// <summary>معرّف المالك — مفتيح خارجي رخوّ (Polymorphic) بفهرس مركّب.</summary>
    public Guid OwnerId { get; set; }

    /// <summary>اسم الملف الأصلي كما رفعه المستخدم (للعرض فقط).</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>المسار النسبي للملف داخل مجلد المرفقات — لا مسارات مطلقة في قاعدة البيانات.</summary>
    public string StoredPath { get; set; } = string.Empty;

    /// <summary>نوع MIME المستنتج من المحتوى لا من الامتداد.</summary>
    public string MimeType { get; set; } = string.Empty;

    /// <summary>الحجم بالبايت — يُرفض ما يتجاوز الحد المعدّل في الإعدادات.</summary>
    public long SizeBytes { get; set; }

    /// <summary>بصمة SHA-256 للمحتوى — لمنع تكرار الملف ومن أجل التحقق لاحقاً.</summary>
    public string Sha256 { get; set; } = string.Empty;

    /// <summary>من رفع الملف.</summary>
    public Guid UploadedBy { get; set; }

    public User Uploader { get; set; } = null!;

    /// <summary>
    /// نتيجة الفحص: <c>Accepted</c> (نوع وحجم سليمان) أو <c>Rejected</c> (رفض)
    /// أو <c>Pending</c> (بانتظار فحص لاحق) — قيم نصية مرنة لا enum ليبقى الجدول قابلاً للتوسّع.
    /// </summary>
    public string ScanStatus { get; set; } = "Pending";

    /// <summary>سبب الرفض إن رُفض (مثال: «نوع المحتوى غير مسموح: executable»).</summary>
    public string? RejectReason { get; set; }

    public DateTimeOffset UploadedAt { get; set; }
}
