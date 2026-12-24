using ECDMS.Domain.Enums;

namespace ECDMS.Application.Reports;

/// <summary>
/// عقد دورة البلاغ (docs/phase-0/04 ج): استقبال بقيد تحقق صارم (T-01)، مراجعة
/// واستكمال، قرار تحقق يوجب سبباً عند الرفض، تحويل إلى حادث يمنع تكراره (T-02)،
/// وربط بلاغين بحادث واحد بمنع الرابط المكرر (T-03) — مع اقتراح نظائر عند الإنشاء
/// لا يمنع التسجيل أبداً (T-17: اقتراح لا منع صامت).
/// كل استدعاء يفرض صلاحية <c>report.*</c> باسم المنفّذ والرفض مدوَّن في audit_logs.
/// </summary>
public interface IReportService
{
    /// <summary>ينشئ بلاغاً برقم فريد ويُرجع نظائره المحتملة للمشغّل (لا يمنع الإنشاء).</summary>
    Task<ReportCreationResult> CreateAsync(
        Guid actorUserId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>كل البلاغات غير المؤرشفة — يتطلب <c>report.view_all</c>.</summary>
    Task<IReadOnlyList<ReportView>> ListAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>بلاغ واحد بتفاصيله — يتطلب <c>report.view_all</c>.</summary>
    Task<ReportView> GetAsync(Guid actorUserId, Guid reportId, CancellationToken cancellationToken = default);

    /// <summary>Received → UnderReview (<c>report.review</c>).</summary>
    Task<ReportView> StartReviewAsync(Guid actorUserId, Guid reportId, CancellationToken cancellationToken = default);

    /// <summary>UnderReview → NeedMoreInfo بسبب معلن (<c>report.review</c>).</summary>
    Task<ReportView> RequestMoreInfoAsync(
        Guid actorUserId,
        Guid reportId,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>NeedMoreInfo → UnderReview بعد الاستكمال (<c>report.edit</c>).</summary>
    Task<ReportView> CompleteInfoAsync(
        Guid actorUserId,
        Guid reportId,
        string? notes,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// قرار التحقق من UnderReview: Verified أو Rejected — والرفض يوجب سبباً يبقى
    /// محفوظاً مع البلاغ (لا حذف للمرفوض) (<c>report.verify</c>).
    /// </summary>
    Task<ReportView> DecideAsync(
        Guid actorUserId,
        Guid reportId,
        ReportDecision decision,
        string? reason,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verified → حادث جديد (يولّد INC داخل المعاملة ويضع رابط Converted) — تحويل بلاغ
    /// محوّل سابقاً = رفض صريح (<c>report.convert</c>).
    /// </summary>
    Task<ReportView> ConvertToIncidentAsync(
        Guid actorUserId,
        Guid reportId,
        ConvertReportRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>ربط بلاغ متحقق بحادث قائم (رابط Related) — المكرر = رفض (<c>report.convert</c>).</summary>
    Task<ReportView> LinkToIncidentAsync(
        Guid actorUserId,
        Guid reportId,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>نفس الربط لكن بالرقم المرجعي للبلاغ (لشاشة تفاصيل الحادث) (<c>report.convert</c>).</summary>
    Task<ReportView> LinkToIncidentByReferenceAsync(
        Guid actorUserId,
        string reportReferenceNo,
        Guid incidentId,
        CancellationToken cancellationToken = default);

    /// <summary>خيارات نموذج الإنشاء: أنواع الأزمات الفعّالة وقنوات الاستقبال المرجعية (<c>report.create</c>).</summary>
    Task<ReportFormOptions> GetFormOptionsAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}

/// <summary>قرار التحقق: قبول البلاغ أو رفضه بسبب مكتوب.</summary>
public enum ReportDecision
{
    Verified,
    Rejected,
}

/// <summary>طلب إنشاء بلاغ — قيدا التحقق (T-01): وصف مقصود ونوع أزمة قائم فعلاً.</summary>
public sealed record CreateReportRequest(
    string Channel,
    string? ReporterName,
    string? ReporterContact,
    Guid IncidentTypeId,
    string Description,
    string? Address,
    decimal? Lat,
    decimal? Lon,
    string SourceKind = "Report");

/// <summary>تفاصيل التحويل إلى حادث — العنوان إلزامي والباقي يرثه من البلاغ إن صُمت.</summary>
public sealed record ConvertReportRequest(
    string Title,
    SeverityLevel Severity,
    string? Description,
    string? Address,
    decimal? Lat,
    decimal? Lon);

/// <summary>نتيجة الإنشاء: البلاغ نفسه + نظائر محتملة لقرار الربط المبرَّر (T-17).</summary>
public sealed record ReportCreationResult(
    ReportView Report,
    IReadOnlyList<ReportView> SimilarReports);

/// <summary>خيارات نموذج البلاغ — من القاعدة لا من قيم ثابتة في الواجهة.</summary>
public sealed record ReportFormOptions(
    IReadOnlyList<IncidentTypeOption> Types,
    IReadOnlyList<ChannelOption> Channels);

/// <summary>نوع أزمة فعّال للإسناد.</summary>
public sealed record IncidentTypeOption(Guid Id, string Code, string NameAr, string Category);

/// <summary>قناة استقبال من القوائم المرجعية.</summary>
public sealed record ChannelOption(string Code, string NameAr);

/// <summary>صورة بلاغ للعرض — بلا أي مادة حساسة.</summary>
public sealed record ReportView(
    Guid Id,
    string ReferenceNo,
    DateTimeOffset ReceivedAt,
    string Channel,
    string? ReporterName,
    string? ReporterContact,
    Guid? IncidentTypeId,
    string? TypeName,
    string Description,
    string? Address,
    decimal? Lat,
    decimal? Lon,
    int CompletenessScore,
    ReportVerificationStatus VerificationStatus,
    Guid? IncidentId,
    string? IncidentReferenceNo,
    string? DecisionReason);
