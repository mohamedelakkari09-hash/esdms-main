namespace ECDMS.Reporting;

/// <summary>
/// ترويسة إلزامية لكل تقرير (معيار القبول A13 — قسم التقارير في المتطلبات):
/// تاريخ الإنشاء ومصدر البيانات ومعد التقرير ومستوى الاعتماد.
/// </summary>
public sealed record ReportMetadata(
    string Title,
    DateTimeOffset GeneratedAt,
    string DataSourceDescription,
    string PreparedBy,
    string ApprovalLevel);
