using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// بلاغ وارد — docs/phase-0/07 أ2: رقم مرجعي فريد RPT-YYYY-NNNN يولّد داخل المعاملة،
/// قناة الاستقبال من ReferenceData (rtype=report_channel)، وحالة التحقق تسير في دورة
/// منفصلة عن الحادث (Received → UnderReview ↔ NeedMoreInfo → Verified/Rejected/Linked).
/// البلاغ لا يُحذف (أوشفة/حذف محظور) — «الرفض» حالة موثّقة بسبب لا انعدام سجل.
/// </summary>
public sealed class IncidentReport
{
    public Guid Id { get; set; }

    /// <summary>رقم مرجعي فريد مثل <c>RPT-2026-0001</c> — يولّد داخل معاملة الإنشاء.</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    /// <summary>وقت الاستقبال الفعلي (يدخله المشغّل، ويُشتق من وقت الإنشاء إن صُمت).</summary>
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>كود القناة في reference_data (rtype=report_channel).</summary>
    public string Channel { get; set; } = string.Empty;

    public string? ReporterName { get; set; }

    public string? ReporterContact { get; set; }

    public Guid? IncidentTypeId { get; set; }

    /// <summary>الوصف — مطلوب عند الإنشاء (قيد تحقق T-01: بلا وصف أو بلا نوع = رفض).</summary>
    public string Description { get; set; } = string.Empty;

    public string? Address { get; set; }

    public decimal? Lat { get; set; }

    public decimal? Lon { get; set; }

    /// <summary>كود المصدر من reference_data (rtype=source_kind).</summary>
    public string SourceKind { get; set; } = "Report";

    /// <summary>درجة اكتمال البيانات (0–100) — تُحسب عند الإنشاء لدعم قرار الاستكمال.</summary>
    public int CompletenessScore { get; set; }

    public ReportVerificationStatus VerificationStatus { get; set; } = ReportVerificationStatus.Received;

    /// <summary>المكلَّف بالمراجعة (اختياري).</summary>
    public Guid? AssignedTo { get; set; }

    /// <summary>الحادث الناتج عن التحويل (يُملأ مع الرابط Converted في report_incidents).</summary>
    public Guid? IncidentId { get; set; }

    /// <summary>سبب قرار الرفض — يبقى محفوظاً مع البلاغ («المرفوض لا يُحذف»).</summary>
    public string? DecisionReason { get; set; }

    public bool IsDemo { get; set; }

    public bool IsArchived { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public IncidentType? IncidentType { get; set; }

    public Incident? Incident { get; set; }

    public List<ReportIncident> ReportIncidents { get; set; } = [];
}
