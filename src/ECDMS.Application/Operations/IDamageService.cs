using ECDMS.Domain.Enums;

namespace ECDMS.Application.Operations;

/// <summary>
/// عقد تسجيل الأضرار (docs/phase-0/07 ج3 و04): حادث واحد يحمل عدة أضرار بتقديرات
/// مختلفة (T-04) — رقم مرجعي DMG-YYYY-NNNN يولّد داخل المعاملة. التقدير المالي الأولي
/// ≠ النهائي، واعتماد نهائي يقفل التعديل والأرشفة؛ لا حذف جسدي (أرشفة R-07).
/// التسجيل خلف <c>damage.record</c> والتعديل خلف <c>damage.edit</c> والاعتماد خلف
/// <c>damage.approve_cost</c>.
/// </summary>
public interface IDamageService
{
    /// <summary>أضرار حادث واحد (الأحدث أولاً) — قراءة خلف <c>incident.view</c>.</summary>
    Task<IReadOnlyList<DamageView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>تسجيل ضرر لحادث قائم (damage.record) برقم فريد داخل المعاملة.</summary>
    Task<DamageView> RecordAsync(
        Guid actorUserId,
        Guid incidentId,
        string damageType,
        string description,
        SeverityLevel severity,
        string? locationDesc,
        decimal? lat,
        decimal? lon,
        DateTimeOffset inspectedAt,
        Guid? inspectionTeamId,
        string? teamName,
        decimal? estInitialCost,
        string? costSource,
        string? requiredAction,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// تعديل ضرر (damage.edit) — الضرر الذي اُعتمدت تكلفته النهائية مقيّد (T-04:
    /// حذف/تعديل ضرر معتمد = محظور).
    /// </summary>
    Task<DamageView> UpdateAsync(
        Guid actorUserId,
        Guid damageId,
        string damageType,
        string description,
        SeverityLevel severity,
        string? locationDesc,
        Guid? inspectionTeamId,
        decimal? estInitialCost,
        string? costSource,
        string? requiredAction,
        DamageRemediationStatus remediationStatus,
        CancellationToken cancellationToken = default);

    /// <summary>اعتماد التكلفة النهائية (damage.approve_cost) — يقفل الضرر ويُدوَّن في التدقيق.</summary>
    Task<DamageView> ApproveCostAsync(
        Guid actorUserId,
        Guid damageId,
        decimal estFinalCost,
        string costSource,
        CancellationToken cancellationToken = default);

    /// <summary>أرشفة ضرر (damage.edit) — مرفوض إذا اُعتمدت تكلفته النهائية (T-04).</summary>
    Task<DamageView> ArchiveAsync(
        Guid actorUserId,
        Guid damageId,
        CancellationToken cancellationToken = default);
}

/// <summary>صورة ضرر للعرض — الخطورة والتقديرات وحالة المعالجة والاعتماد.</summary>
public sealed record DamageView(
    Guid Id,
    string ReferenceNo,
    Guid IncidentId,
    string DamageType,
    string? LocationDesc,
    decimal? Lat,
    decimal? Lon,
    SeverityLevel Severity,
    DateTimeOffset InspectedAt,
    Guid? InspectionTeamId,
    string? InspectionTeamName,
    string? TeamName,
    string Description,
    decimal? EstInitialCost,
    decimal? EstFinalCost,
    string? CostSource,
    string? RequiredAction,
    DamageRemediationStatus RemediationStatus,
    bool IsCostApproved,
    bool IsArchived);
