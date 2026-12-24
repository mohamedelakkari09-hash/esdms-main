using ECDMS.Domain.Enums;
using ECDMS.Domain.Rules;
using ECDMS.Infrastructure.Data.Entities;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// بذر قواعد الانتقال (status_transition_rules) من مصفوفتي Domain المكتوبتين (قاعدة R-01):
/// نطاقان في جدول واحد بعمود subject — <c>incident</c> و<c>task</c> (المرحلة الرابعة)،
/// والفهرس الفريد مركّب بالsubject حتى لا تتعارض دورتا الحياة.
/// الصلاحية تُشتق حسب النطاق والهدف: إغلاق اعتيادي <c>incident.close</c>، وإغلاق استثنائي
/// <c>incident.close_override</c> (R-06)، وإعادة فتح <c>incident.reopen</c>؛ ومهامياً:
/// الإسناد <c>task.assign</c>، والإنجاز <c>task.report_completion</c>، وإعادة الفتح بعد رفض
/// الاعتماد <c>task.approve</c>، والباقي <c>task.update_status</c>.
/// </summary>
internal static class StatusTransitionRuleSeed
{
    /// <summary>حالات الإغلاق الاستثنائي المسموح R-06 خارج المسار الاعتيادي.</summary>
    /// <remarks>يجب أن يُعلَّم قبل <see cref="IncidentRules"/>: البادئات الساكنة تُنفَّذ بترتيب الإعلان.</remarks>
    private static readonly IncidentStatus[] ExceptionalCloseFroms =
    [
        IncidentStatus.Responding,
        IncidentStatus.FieldMonitoring,
        IncidentStatus.UnderControl,
        IncidentStatus.Recovering,
    ];

    /// <summary>(الsubject، من، إلى، الصلاحية، السبب إلزامي) — لكلتا دورتي الحياة.</summary>
    public static readonly (string Subject, string From, string To, string Permission, bool RequiresReason)[] All =
        [.. IncidentRules(), .. TaskRules()];

    private static (string, string, string, string, bool)[] IncidentRules()
    {
        var rows = new List<(string, string, string, string, bool)>();

        foreach (var from in Enum.GetValues<IncidentStatus>())
        {
            foreach (var to in IncidentStatusTransitions.AllowedTransitions(from))
            {
                rows.Add((StatusTransitionRule.IncidentSubject,
                    from.ToString(), to.ToString(), IncidentPermissionFor(from, to),
                    IncidentStatusTransitions.RequiresReason(from, to)));
            }
        }

        foreach (var from in ExceptionalCloseFroms)
        {
            rows.Add((StatusTransitionRule.IncidentSubject,
                from.ToString(),
                IncidentStatus.Closed.ToString(),
                "incident.close_override",
                true));
        }

        return rows.ToArray();
    }

    private static (string, string, string, string, bool)[] TaskRules()
    {
        var rows = new List<(string, string, string, string, bool)>();

        foreach (var from in Enum.GetValues<TaskStatus>())
        {
            foreach (var to in TaskStatusTransitions.AllowedTransitions(from))
            {
                rows.Add((StatusTransitionRule.TaskSubject,
                    from.ToString(), to.ToString(), TaskPermissionFor(from, to),
                    TaskReasonFor(from, to)));
            }
        }

        return rows.ToArray();
    }

    private static string IncidentPermissionFor(IncidentStatus from, IncidentStatus to) => to switch
    {
        IncidentStatus.Closed when from == IncidentStatus.AwaitingFinalReview => "incident.close",
        IncidentStatus.Closed => "incident.close_override",
        IncidentStatus.Reopened => "incident.reopen",
        _ => "incident.transition",
    };

    /// <summary>السبب إلزامي في الإغلاق وإعادة الفتح (R-02/R-03) والعودة من المراجعة النهائية.</summary>
    private static bool TaskReasonFor(TaskStatus from, TaskStatus to) =>
        to is TaskStatus.Cancelled
            || (from == TaskStatus.Completed && to == TaskStatus.InProgress) // رفض الاعتماد
            || (from == TaskStatus.Cancelled && to == TaskStatus.New);        // استرجاع قرار الإلغاء

    /// <summary>الإنجاز خلف task.report_completion والإسناد خلف task.assign وفتح الاعتماد خلف task.approve.</summary>
    private static string TaskPermissionFor(TaskStatus from, TaskStatus to) => to switch
    {
        TaskStatus.Assigned => "task.assign",
        TaskStatus.Completed => "task.report_completion",
        TaskStatus.InProgress when from == TaskStatus.Completed => "task.approve",
        _ => "task.update_status",
    };
}
