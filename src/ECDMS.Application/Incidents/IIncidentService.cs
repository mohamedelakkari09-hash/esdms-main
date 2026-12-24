using ECDMS.Domain.Enums;

namespace ECDMS.Application.Incidents;

/// <summary>
/// عقد دورة حياة الحادث (docs/phase-0/04 ب): الانتقالات تمرّ عبر جدول القواعد النشط
/// (R-01) مع فرض الصلاحية المطلوبة للقاعدة وسبب إلزامي حيث تفرضه R-02/R-03، وكل انتقال
/// يكتب سطراً في incident_status_history الإضافة-فقط (R-04). تغيير الخطورة عملية
/// منفصلة توجب سبباً وتُدوَّن في التدقيق (R-05)، والإغلاق الاستثنائي خارج المسار
/// الاعتيادي يحتاج incident.close_override ويظهر في التدقيق (R-06).
/// </summary>
public interface IIncidentService
{
    /// <summary>يُطلق عند إنشاء أو تحديث حادث — لمزامنة Views.</summary>
    event EventHandler<IncidentChangedEventArgs>? IncidentChanged;

    /// <summary>الحوادث غير المؤرشفة مع نوعها — يتطلب <c>incident.view</c>.</summary>
    Task<IReadOnlyList<IncidentView>> ListAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>إنشاء حادث جديد — يتطلب صلاحية incident.create.</summary>
    Task<IncidentView> CreateAsync(
        Guid actorUserId,
        CreateIncidentRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>حادث بسجل انتقالاته الكامل — يتطلب <c>incident.view</c>.</summary>
    Task<IncidentView> GetAsync(Guid actorUserId, Guid incidentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// ينفّذ انتقال حالة واحداً وفق القاعدة النشطة (من، إلى): انتقال غير مسموح جدولياً
    /// = رفض (T-21)، والسبب إلزامي حيث تلزم القاعدة — الإغلاق شرطه ≥ 10 أحرف (R-02).
    /// </summary>
    Task<IncidentView> TransitionAsync(
        Guid actorUserId,
        Guid incidentId,
        IncidentStatus toStatus,
        string? reason,
        string? notes,
        CancellationToken cancellationToken = default);

    /// <summary>تغيير الخطورة — ليس انتقالاً (R-05): سبب إلزامي وقيد في audit_logs.</summary>
    Task<IncidentView> ChangeSeverityAsync(
        Guid actorUserId,
        Guid incidentId,
        SeverityLevel severity,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>تحديث إحداثيات الحادث (خط العرض/خط الطول) — يتطلب صلاحية incident.update.</summary>
    Task<IncidentView> UpdateCoordinatesAsync(
        Guid actorUserId,
        Guid incidentId,
        decimal? lat,
        decimal? lon,
        CancellationToken cancellationToken = default);
}

/// <summary>引数 تغيير حادث — لمزامنة Views.</summary>
public sealed class IncidentChangedEventArgs : EventArgs
{
    public Guid IncidentId { get; }
    public string ReferenceNo { get; }
    public bool IsNew { get; }

    public IncidentChangedEventArgs(Guid incidentId, string referenceNo, bool isNew)
    {
        IncidentId = incidentId;
        ReferenceNo = referenceNo;
        IsNew = isNew;
    }
}
public sealed record CreateIncidentRequest(
    Guid? IncidentTypeId,
    string Title,
    string Description,
    string? Address,
    decimal? Lat,
    decimal? Lon,
    SeverityLevel Severity);

/// <summary>صورة حادث للعرض مع آخر سجل انتقالاته.</summary>
public sealed record IncidentView(
    Guid Id,
    string ReferenceNo,
    Guid? IncidentTypeId,
    string? TypeName,
    string Title,
    string Description,
    string? Address,
    decimal? Lat,
    decimal? Lon,
    SeverityLevel Severity,
    IncidentStatus Status,
    DateTimeOffset DiscoveredAt,
    DateTimeOffset? ClosedAt,
    string? CloseReason,
    string? ReopenReason,
    IReadOnlyList<StatusChangeView> StatusHistory);

/// <summary>سطر واحد في سجل الانتقالات — من/إلى والمنفّذ والوقت والسبب والملاحظات.</summary>
public sealed record StatusChangeView(
    IncidentStatus FromStatus,
    IncidentStatus ToStatus,
    string? ChangedByUsername,
    DateTimeOffset ChangedAt,
    string? Reason,
    string? Notes);
