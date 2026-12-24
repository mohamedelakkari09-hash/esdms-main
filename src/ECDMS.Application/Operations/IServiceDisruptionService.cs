using ECDMS.Domain.Enums;

namespace ECDMS.Application.Operations;

/// <summary>
/// عقد الخدمات المتأثرة (docs/phase-0/07 ج5 و04 R-02): انقطاع خدمة مرتبط بحادث —
/// التسجيل خلف <c>service.manage</c> والاستعادة خلف <c>service.restore</c>.
/// فحص R-02 عند إغلاق الحادث يشترط أن تكون كل خدماته المتأثرة مستعادة (لا نشطة).
/// الاستعادة تملأ restored_at وتغيّر الحالة في معاملة واحدة.
/// </summary>
public interface IServiceDisruptionService
{
    /// <summary>قائمة الخدمات البلدية الفعّالة — قراءة خلف <c>service.view</c>.</summary>
    Task<IReadOnlyList<MunicipalServiceOption>> ListServicesAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>انقطاعات حادث واحد (النشطة أولاً) — قراءة خلف <c>incident.view</c>.</summary>
    Task<IReadOnlyList<ServiceDisruptionView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>تسجيل انقطاع خدمة عن حادث قائم (service.manage).</summary>
    Task<ServiceDisruptionView> RecordAsync(
        Guid actorUserId,
        Guid serviceId,
        Guid incidentId,
        string? impactScope,
        string? responsibleUnit,
        string? plannedAction,
        DateTimeOffset outageStart,
        CancellationToken cancellationToken = default);

    /// <summary>استعادة خدمة (service.restore) — تملأ وقت الاستعادة وتسجّل الملاحظات.</summary>
    Task<ServiceDisruptionView> RestoreAsync(
        Guid actorUserId,
        Guid disruptionId,
        string? notes,
        CancellationToken cancellationToken = default);
}

/// <summary>خدمة بلدية فعّالة للإسناد في النموذج.</summary>
public sealed record MunicipalServiceOption(Guid Id, string Code, string NameAr, string Category);

/// <summary>صورة انقطاع خدمة للعرض — الحالة ووقتا الانقطاع والاستعادة.</summary>
public sealed record ServiceDisruptionView(
    Guid Id,
    Guid ServiceId,
    string ServiceName,
    Guid IncidentId,
    string? ImpactScope,
    string? ResponsibleUnit,
    string? PlannedAction,
    DateTimeOffset OutageStart,
    DateTimeOffset? RestoredAt,
    ServiceDisruptionStatus Status,
    string? Notes);
