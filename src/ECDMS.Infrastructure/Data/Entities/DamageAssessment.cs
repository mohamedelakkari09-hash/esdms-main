using ECDMS.Domain.Enums;

namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// ضرر مسجَّل لحادث — docs/phase-0/07 (ج3): رقم مرجعي DMG-YYYY-NNNN يولّد داخل المعاملة،
/// حادث واحد قد يحمل عدة أضرار بتقديرات مختلفة (T-04)، والميزان المالي أولي ≠ نهائي
/// (حقلان + مصدر). اعتماد التكلفة النهائية يمنع التعديل والأرشفة لاحقاً؛ «الحذف» أرشفة (R-07).
/// </summary>
public sealed class DamageAssessment
{
    public Guid Id { get; set; }

    /// <summary>رقم مرجعي فريد مثل <c>DMG-2026-0001</c>.</summary>
    public string ReferenceNo { get; set; } = string.Empty;

    public Guid IncidentId { get; set; }

    public Incident Incident { get; set; } = null!;

    /// <summary>نوع الضرر (بنية تحتية/بيئة/ممتلكات…).</summary>
    public string DamageType { get; set; } = string.Empty;

    public string? LocationDesc { get; set; }

    public decimal? Lat { get; set; }

    public decimal? Lon { get; set; }

    public SeverityLevel Severity { get; set; } = SeverityLevel.Medium;

    public DateTimeOffset InspectedAt { get; set; }

    /// <summary>فريق المعاينة — ربط بجدول الفرق (MD-05).</summary>
    public Guid? InspectionTeamId { get; set; }

    public Team? InspectionTeam { get; set; }

    /// <summary>اسم الفريق المعاين (نص حر — للتوافق مع السجلات القديمة).</summary>
    public string? TeamName { get; set; }

    public string Description { get; set; } = string.Empty;

    /// <summary>التقدير المالي الأولي.</summary>
    public decimal? EstInitialCost { get; set; }

    /// <summary>التقدير النهائي — يُملأ عند الاعتماد وحده (لا معاملة مالية في V1).</summary>
    public decimal? EstFinalCost { get; set; }

    /// <summary>مصدر التقدير (معاينة/عروض أسعار/جدول مرجعي…).</summary>
    public string? CostSource { get; set; }

    /// <summary>الإجراء المطلوب (إصلاح/تعويض/مراقبة…).</summary>
    public string? RequiredAction { get; set; }

    public DamageRemediationStatus RemediationStatus { get; set; } = DamageRemediationStatus.Open;

    /// <summary>هل اُعتمدت التكلفة النهائية؟ — يقفل التعديل والأرشفة (T-04).</summary>
    public bool IsCostApproved { get; set; }

    public Guid? CostApprovedBy { get; set; }

    public DateTimeOffset? CostApprovedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public bool IsArchived { get; set; }
}
