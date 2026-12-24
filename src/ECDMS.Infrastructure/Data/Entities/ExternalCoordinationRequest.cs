using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// طلب تنسيق مع جهة خارجية — docs/phase-0/07 (ج5): رقم مرجعي EXT-YYYY-NNNN يولّد داخل
/// المعاملة، وحالة تبدأ Requested وتُوثَّق بالرد (T-09/T-10): لا إرسال آلي (D-09) —
/// تسجيل يدوي للمراسلة وردّها. رفض الطلب يبقى موثقاً مع الطلب (لا حذف).
/// جهة الطلب تُمثَّل بصف في دليل الجهات (organizations بنوع External) — قرار موثّق
/// بدل جدول دليل ثانٍ مكرَّر.
/// </summary>
public sealed class ExternalCoordinationRequest
{
    public Guid Id { get; set; }

    /// <summary>رقم مرجعي فريد مثل <c>EXT-2026-0001</c>.</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    public Guid OrgId { get; set; }

    public Organization Org { get; set; } = null!;

    public Guid IncidentId { get; set; }

    public Incident Incident { get; set; } = null!;

    /// <summary>نوع الدعم المطلوب (إغاثة/فني/مواد…).</summary>
    public string SupportType { get; set; } = string.Empty;

    /// <summary>رقم الخطاب المرجعي اليدوي — يدخله المشغّل إن وُجد.</summary>
    public string? LetterNo { get; set; }

    public DateTimeOffset ReferredAt { get; set; }

    /// <summary>وقت الرد من الجهة.</summary>
    public DateTimeOffset? RespondedAt { get; set; }

    public CoordinationStatus Status { get; set; } = CoordinationStatus.Requested;

    public Guid RequestedBy { get; set; }

    /// <summary>ملاحظات الرد — تبقى مع الطلب سواء كان قبولاً أم رفضاً.</summary>
    public string? ResponseNotes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsArchived { get; set; }
}
