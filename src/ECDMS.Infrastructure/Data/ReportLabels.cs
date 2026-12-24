using ECDMS.Domain.Enums;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// تسميات عربية للتقارير (PDF/Excel) — الطبقة لا تصل لواجهة، فنصوص التصدير
/// تُبنى هنا. نفس معجم الشاشات (IncidentStatusLabels/TaskStatusLabels) مع سلامة
/// «القيمة الخام» كمصمت للقيمة غير المتوقعة بدل نص وهمي.
/// </summary>
public static class ReportLabels
{
    public static string Of(IncidentStatus status) => status switch
    {
        IncidentStatus.New => "جديد",
        IncidentStatus.UnderReview => "قيد المراجعة",
        IncidentStatus.NeedMoreInfo => "بحاجة إلى استكمال",
        IncidentStatus.Verifying => "قيد التحقق",
        IncidentStatus.Confirmed => "مؤكد",
        IncidentStatus.Assessing => "قيد التقييم",
        IncidentStatus.AwaitingApproval => "بانتظار الاعتماد",
        IncidentStatus.Responding => "قيد الاستجابة",
        IncidentStatus.FieldMonitoring => "مراقبة ميدانية",
        IncidentStatus.UnderControl => "تحت السيطرة",
        IncidentStatus.Recovering => "قيد التعافي",
        IncidentStatus.AwaitingFinalReview => "بانتظار المراجعة النهائية",
        IncidentStatus.Closed => "مغلق",
        IncidentStatus.Reopened => "مُعاد فتحه",
        _ => status.ToString(),
    };

    public static string Of(SeverityLevel severity) => severity switch
    {
        SeverityLevel.Critical => "طارئ",
        SeverityLevel.High => "عاجل",
        SeverityLevel.Medium => "متوسط",
        SeverityLevel.Low => "منخفض",
        _ => severity.ToString(),
    };

    public static string Of(TaskStatus status) => status switch
    {
        TaskStatus.New => "جديدة",
        TaskStatus.Assigned => "مُسندة",
        TaskStatus.InProgress => "قيد التنفيذ",
        TaskStatus.OnHold => "معلّقة",
        TaskStatus.WaitingExternal => "بانتظار جهة خارجية",
        TaskStatus.Completed => "منجزة",
        TaskStatus.Cancelled => "ملغاة",
        _ => status.ToString(),
    };

    public static string Of(TaskPriority priority) => priority switch
    {
        TaskPriority.Low => "منخفضة",
        TaskPriority.Normal => "عادية",
        TaskPriority.High => "عالية",
        TaskPriority.Critical => "حرجة",
        _ => priority.ToString(),
    };

    public static string Of(TeamStatus status) => status switch
    {
        TeamStatus.Available => "متاح",
        TeamStatus.Deployed => "مُوجَّه",
        TeamStatus.OffDuty => "خارج الخدمة",
        _ => status.ToString(),
    };

    public static string Of(ServiceDisruptionStatus status) => status switch
    {
        ServiceDisruptionStatus.Active => "نشطة",
        ServiceDisruptionStatus.Restored => "مستعادة",
        _ => status.ToString(),
    };

    public static string Of(DamageRemediationStatus status) => status switch
    {
        DamageRemediationStatus.Open => "قيد الانتظار",
        DamageRemediationStatus.InProgress => "قيد المعالجة",
        DamageRemediationStatus.Completed => "مُعالج",
        _ => status.ToString(),
    };

    public static string Of(CoordinationStatus status) => status switch
    {
        CoordinationStatus.Requested => "مُحرَّر",
        CoordinationStatus.Received => "مُستلَم",
        CoordinationStatus.Declined => "مرفوض",
        CoordinationStatus.Ongoing => "جارٍ",
        CoordinationStatus.Closed => "مغلق",
        _ => status.ToString(),
    };

    public static string Of(ReportVerificationStatus status) => status switch
    {
        ReportVerificationStatus.Received => "جديد",
        ReportVerificationStatus.UnderReview => "قيد المراجعة",
        ReportVerificationStatus.NeedMoreInfo => "بحاجة إلى استكمال",
        ReportVerificationStatus.Verified => "متحقق منه",
        ReportVerificationStatus.Rejected => "مرفوض",
        ReportVerificationStatus.Linked => "مرتبط بحادث",
        _ => status.ToString(),
    };

    /// <summary>نوع التقييم: أولي/ميداني (قيمة Kind نصية في07).</summary>
    public static string OfRiskKind(string kind) => kind switch
    {
        "Initial" => "أولي",
        "Field" => "ميداني",
        _ => kind,
    };
}
