using ECDMS.Domain.Enums;

namespace ECDMS.Domain.Rules;

/// <summary>
/// مصفوفة الانتقالات المسموحة لدورة حياة الحادث (قاعدة R-01 في docs/phase-0/04-workflows.md).
/// منطق نقي بلا اعتماديات — يُختبر في ECDMS.UnitTests ويستعمل لاحقاً من طبقة الخدمات.
/// القواعد النهائية (R-02..R-08) تُفعَّل مع كيانات الحوادث في المرحلة الثالثة.
/// </summary>
public static class IncidentStatusTransitions
{
    private static readonly Dictionary<IncidentStatus, IncidentStatus[]> Allowed =
        new Dictionary<IncidentStatus, IncidentStatus[]>
        {
            [IncidentStatus.New] = [IncidentStatus.UnderReview],
            [IncidentStatus.UnderReview] = [IncidentStatus.NeedMoreInfo, IncidentStatus.Verifying],
            [IncidentStatus.NeedMoreInfo] = [IncidentStatus.UnderReview, IncidentStatus.Verifying],
            [IncidentStatus.Verifying] = [IncidentStatus.Confirmed, IncidentStatus.UnderReview],
            [IncidentStatus.Confirmed] = [IncidentStatus.Assessing],
            [IncidentStatus.Assessing] = [IncidentStatus.AwaitingApproval, IncidentStatus.Responding],
            [IncidentStatus.AwaitingApproval] = [IncidentStatus.Responding, IncidentStatus.Assessing],
            [IncidentStatus.Responding] = [IncidentStatus.FieldMonitoring, IncidentStatus.UnderControl],
            [IncidentStatus.FieldMonitoring] = [IncidentStatus.UnderControl],
            [IncidentStatus.UnderControl] = [IncidentStatus.Recovering],
            [IncidentStatus.Recovering] = [IncidentStatus.AwaitingFinalReview],
            [IncidentStatus.AwaitingFinalReview] = [IncidentStatus.Closed, IncidentStatus.Recovering],
            [IncidentStatus.Closed] = [IncidentStatus.Reopened],
            [IncidentStatus.Reopened] = [IncidentStatus.Verifying, IncidentStatus.Responding],
        };

    /// <summary>الحالات التي يُسمح الانتقال إليها من الحالة الحالية.</summary>
    public static IReadOnlyList<IncidentStatus> AllowedTransitions(IncidentStatus from)
        => Allowed.TryGetValue(from, out var next) ? next : [];

    /// <summary>هل الانتقال مسموح؟ (الانتقال لنفس الحالة مرفوض).</summary>
    public static bool CanTransition(IncidentStatus from, IncidentStatus to)
        => from != to && AllowedTransitions(from).Contains(to);

    /// <summary>
    /// هل يتطلب الانتقال سبباً إلزامياً؟ (قواعد R-03/R-06: الإغلاق وإعادة الفتح).
    /// </summary>
    public static bool RequiresReason(IncidentStatus from, IncidentStatus to)
        => to is IncidentStatus.Closed or IncidentStatus.Reopened
           || (from == IncidentStatus.AwaitingFinalReview && to == IncidentStatus.Recovering);

    /// <summary>إغلاق خارج المسار الاعتيادي = استثناء R-06 (يتطلب صلاحية override في طبقة الخدمة).</summary>
    public static bool IsExceptionalClose(IncidentStatus from, IncidentStatus to)
        => to == IncidentStatus.Closed && from != IncidentStatus.AwaitingFinalReview;
}
