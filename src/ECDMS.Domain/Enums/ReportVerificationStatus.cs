namespace ECDMS.Domain.Enums;

/// <summary>حالة التحقق من البلاغ — دورة البلاغ المنفصلة عن الحادث.</summary>
public enum ReportVerificationStatus
{
    Received,
    UnderReview,
    NeedMoreInfo,
    Verified,
    Rejected,
    Linked, // رُبط بحادث قائم دون تحويله
}
