namespace ECDMS.Domain.Enums;

/// <summary>حالات المهمة — docs/phase-0/04-workflows.md (تدفق المهمة).</summary>
public enum TaskStatus
{
    New,
    Assigned,
    InProgress,
    OnHold,
    WaitingExternal,
    Completed,
    Cancelled,
}
