using ECDMS.Domain.Enums;

namespace ECDMS.Application.Operations;

/// <summary>
/// عقد التنسيق مع الجهات الخارجية (docs/phase-0/07 ج5 و04): طلب دعم برقم مرجعي
/// EXT-YYYY-NNNN يولّد داخل المعاملة (T-09: بلا جهة = رفض)، وتسجيل الرد يملأ وقت
/// الرد والملاحظة ويوثّق الحالة (T-10: رد على طلب مغلق = رفض). لا إرسال آلي (D-09) —
/// تسجيل يدوي للمراسلة وردّها خلف <c>liaison.create_request</c> و
/// <c>liaison.record_response</c>؛ دليل الجهات خلف <c>liaison.view</c>.
/// </summary>
public interface ICoordinationService
{
    /// <summary>دليل الجهات الخارجية (organizations بنوع External) — خلف <c>liaison.view</c>.</summary>
    Task<IReadOnlyList<ExternalOrgOption>> ListOrganizationsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// إضافة جهة خارجية إلى الدليل (خلف <c>refdata.manage</c>): اسم فريد بين الجهات
    /// غير المؤرشفة — الدليل بذر أولي ثم تحريره بيد المشغّل لا بذر صامت متكرر.
    /// </summary>
    Task<ExternalOrgOption> CreateOrganizationAsync(
        Guid actorUserId,
        string nameAr,
        string? contactInfo,
        CancellationToken cancellationToken = default);

    /// <summary>تعديل اسم جهة أو بيانات اتصالها (خلف <c>refdata.manage</c>) بقيد تدقيق قبل/بعد.</summary>
    Task<ExternalOrgOption> UpdateOrganizationAsync(
        Guid actorUserId,
        Guid orgId,
        string nameAr,
        string? contactInfo,
        CancellationToken cancellationToken = default);

    /// <summary>طلبات التنسيق (الأحدث أولاً) — قراءة خلف <c>liaison.view</c>.</summary>
    Task<IReadOnlyList<CoordinationRequestView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>طلبات تنسيق حادث واحد — قراءة خلف <c>liaison.view</c>.</summary>
    Task<IReadOnlyList<CoordinationRequestView>> ListForIncidentAsync(
        Guid actorUserId,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>فتح طلب دعم من جهة خارجية (liaison.create_request) — بلا جهة = رفض (T-09).</summary>
    Task<CoordinationRequestView> CreateRequestAsync(
        Guid actorUserId,
        Guid orgId,
        Guid incidentId,
        string supportType,
        string? letterNo,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// تسجيل رد الجهة (liaison.record_response): Received/Declined مع ملاحظة تبقى مع الطلب؛
    /// الرد على طلب مغلق أو مُردَّد سابقاً = رفض (T-10).
    /// </summary>
    Task<CoordinationRequestView> RecordResponseAsync(
        Guid actorUserId,
        Guid requestId,
        CoordinationStatus status,
        string? responseNotes,
        CancellationToken cancellationToken = default);

    /// <summary>إغلاق طلب منسَّق (liaison.record_response) بعد توثيق الرد — السبب إلزامي.</summary>
    Task<CoordinationRequestView> CloseAsync(
        Guid actorUserId,
        Guid requestId,
        string reason,
        CancellationToken cancellationToken = default);
}

/// <summary>جهة خارجية من الدليل للإسناد في النموذج.</summary>
public sealed record ExternalOrgOption(Guid Id, string NameAr, string? ContactInfo);

/// <summary>صورة طلب تنسيق للعرض — الجهة والحالة والمرجع والرد.</summary>
public sealed record CoordinationRequestView(
    Guid Id,
    string ReferenceNo,
    Guid OrgId,
    string OrgNameAr,
    Guid IncidentId,
    string IncidentReferenceNo,
    string SupportType,
    string? LetterNo,
    DateTimeOffset ReferredAt,
    DateTimeOffset? RespondedAt,
    CoordinationStatus Status,
    string? ResponseNotes);
