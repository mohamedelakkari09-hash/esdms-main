using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Domain.Rules;

/// <summary>مصفوفة انتقالات المهمة — docs/phase-0/04-workflows.md (تدفق المهمة).</summary>
public static class TaskStatusTransitions
{
    private static readonly Dictionary<TaskStatus, TaskStatus[]> Allowed =
        new Dictionary<TaskStatus, TaskStatus[]>
        {
            [TaskStatus.New] = [TaskStatus.Assigned, TaskStatus.Cancelled],
            [TaskStatus.Assigned] = [TaskStatus.InProgress, TaskStatus.Cancelled],
            [TaskStatus.InProgress] = [TaskStatus.OnHold, TaskStatus.WaitingExternal, TaskStatus.Completed, TaskStatus.Cancelled],
            [TaskStatus.OnHold] = [TaskStatus.InProgress, TaskStatus.Cancelled],
            [TaskStatus.WaitingExternal] = [TaskStatus.InProgress, TaskStatus.Cancelled],
            [TaskStatus.Completed] = [TaskStatus.InProgress], // إعادة فتح عند رفض الاعتماد
            [TaskStatus.Cancelled] = [TaskStatus.New],        // استرجاع قرار الإلغاء
        };

    public static IReadOnlyList<TaskStatus> AllowedTransitions(TaskStatus from)
        => Allowed.TryGetValue(from, out var next) ? next : [];

    public static bool CanTransition(TaskStatus from, TaskStatus to)
        => from != to && AllowedTransitions(from).Contains(to);

    /// <summary>إنجاز المهمة يتطلب تقرير إنجاز (يُفرض في طبقة الخدمة).</summary>
    public static bool RequiresCompletionReport(TaskStatus to) => to == TaskStatus.Completed;
}
