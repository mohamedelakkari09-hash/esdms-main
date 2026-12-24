namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// رابط بلاغ ↔ حادث (N:M) — docs/phase-0/07 أ2 و04 ج: التحويل يولّد رابط Converted،
/// وربط بلاغ آخر بحادث قائم يولّد Related؛ ومنع التحويل المزدوج يُفَرَّغ على تفرّد
/// (report_id, incident_id) وعلى حالة البلاغ لا على صمت الواجهة.
/// </summary>
public sealed class ReportIncident
{
    public Guid ReportId { get; set; }

    public Guid IncidentId { get; set; }

    /// <summary><c>Converted</c> (حادث نتج من البلاغ) أو <c>Related</c> (ربط بحادث قائم).</summary>
    public string LinkKind { get; set; } = "Related";

    public DateTimeOffset LinkedAt { get; set; }

    /// <summary>من نفّذ الرابط — يبقى في السجل حتى لو اختفى المستخدم لاحقاً.</summary>
    public Guid LinkedBy { get; set; }

    public IncidentReport Report { get; set; } = null!;

    public Incident Incident { get; set; } = null!;
}
