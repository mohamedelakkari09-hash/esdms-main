namespace ECDMS.Domain.Enums;

/// <summary>
/// دورة حياة الحادث — الأكواد مثبتة وفق docs/phase-0/04-workflows.md،
/// والنصوص العربية تُدار من البيانات المرجعية لا من الكود.
/// </summary>
public enum IncidentStatus
{
    New,
    UnderReview,
    NeedMoreInfo,
    Verifying,
    Confirmed,
    Assessing,
    AwaitingApproval,
    Responding,
    FieldMonitoring,
    UnderControl,
    Recovering,
    AwaitingFinalReview,
    Closed,
    Reopened,
}
