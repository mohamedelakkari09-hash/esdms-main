using ECDMS.Domain.Enums;

namespace ECDMS.Application.Dashboard;

/// <summary>
/// عقد لوحة القيادة (docs/phase-0/06 شاشة 2 و02 A1/T-24): كل مؤشر محسوب
/// باستعلام مباشر على قاعدة البيانات وقت الفتح — لا رقم ثابت ولا ذاكرة كاش.
/// كل بلاطة خلف صلاحيتها؛ ما لا يملكه المستخدم يظهر «غير متاح» بسبب ظاهر
/// (قاعدة: إخفاء العناصر غير المسموح بها مع سبب، لا رقم وهمي).
/// </summary>
public interface IDashboardService
{
    /// <summary>لقطة المؤشرات الحية + آخر البلاغات والحوادث + زمن الاستجابة.</summary>
    Task<DashboardSnapshot> GetSnapshotAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}

/// <summary>بلاطة مؤشر واحدة: قيمة نصية جاهزة + سبب التوفّر أو سبب المنع.</summary>
public sealed record IndicatorTile(
    string Key,
    string TitleAr,
    string Value,
    string Hint,
    bool IsAvailable);

/// <summary>بلاغ من آخر ما وصل — للجدول المصغّر في لوحة القيادة.</summary>
public sealed record LatestReportRow(
    string ReferenceNo,
    DateTimeOffset ReceivedAt,
    string Channel,
    ReportVerificationStatus VerificationStatus);

/// <summary>حادث من آخر ما سُجّل — يُفتح من لوحة القيادة بمسار التفاصيل.</summary>
public sealed record LatestIncidentRow(
    Guid Id,
    string ReferenceNo,
    string Title,
    IncidentStatus Status,
    SeverityLevel Severity,
    DateTimeOffset CreatedAt);

/// <summary>لقطة لوحة القيادة كاملة وقت الفتح.</summary>
public sealed record DashboardSnapshot(
    IReadOnlyList<IndicatorTile> Indicators,
    IReadOnlyList<LatestReportRow> LatestReports,
    IReadOnlyList<LatestIncidentRow> LatestIncidents,
    bool CanViewReports,
    bool CanViewIncidents,
    double? AverageResponseMinutes,
    DateTimeOffset GeneratedAt);
