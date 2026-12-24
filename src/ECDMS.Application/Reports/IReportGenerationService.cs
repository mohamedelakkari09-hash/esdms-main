namespace ECDMS.Application.Reports;

/// <summary>
/// عقد مركز التقارير (docs/phase-0/02 بند 12 وD-08): كتالوج تقارير قائمة بلا
/// مصمم مرئي، كل تقرير يُبنى باستعلام مباشر على قاعدة البيانات لفترة محددة،
/// ثم يُصدَّر PDF (QuestPDF) أو Excel (ClosedXML) من **الكيان المبني نفسه**
/// فلا يمكن أن تختلف أرقام التصدير عن المعاينة (T-16).
/// البناء خلف <c>report_gen.view</c> + صلاحية التقرير المذكورة في تعريفه،
/// والتصدير خلف <c>report_gen.export</c>.
/// </summary>
public interface IReportGenerationService
{
    /// <summary>كتالوج التقارير المتاحة (11 تقريراً) خلف <c>report_gen.view</c>.</summary>
    Task<IReadOnlyList<ReportDefinition>> ListDefinitionsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// بناء تقرير لفترة: مؤشرات + جدول بأعمدة عربية — استعلام حيّ لحظة البناء،
    /// ويرفض إن لم يملك المستخدم صلاحية التقرير (<c>RequiredPermission</c>).
    /// </summary>
    Task<GeneratedReport> BuildAsync(
        Guid actorUserId,
        string reportKey,
        DateTimeOffset from,
        DateTimeOffset until,
        CancellationToken cancellationToken = default);

    /// <summary>تصدير PDF للتقرير المبني — خلف <c>report_gen.export</c>.</summary>
    Task<ExportResult> ExportPdfAsync(
        Guid actorUserId,
        GeneratedReport report,
        string filePath,
        CancellationToken cancellationToken = default);

    /// <summary>تصدير Excel (.xlsx) للتقرير المبني — خلف <c>report_gen.export</c>.</summary>
    Task<ExportResult> ExportExcelAsync(
        Guid actorUserId,
        GeneratedReport report,
        string filePath,
        CancellationToken cancellationToken = default);
}

/// <summary>تعريف تقرير في الكتالوج: مفتاح دائم + عنوان ووصف عربيان + صلاحية بنائه.</summary>
public sealed record ReportDefinition(
    string Key,
    string TitleAr,
    string DescriptionAr,
    string RequiredPermission);

/// <summary>مؤشر واحد في ترويسة التقرير (تباين محسوب من نفس الاستعلام).</summary>
public sealed record ReportMetric(string LabelAr, string Value);

/// <summary>
/// تقرير مبني جاهز للعرض أو التصدير: ترويسة (الفترة والمعدّ ووقت التوليد)
/// + مؤشرات + جدول أعمدة/صفوف — التصديران يأكلان هذا الكيان لا قاعدة جديدة.
/// </summary>
public sealed record GeneratedReport(
    string Key,
    string TitleAr,
    string DescriptionAr,
    DateTimeOffset From,
    DateTimeOffset To,
    string PreparedBy,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ReportMetric> Metrics,
    IReadOnlyList<string> ColumnHeaders,
    IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>ملف تصدير منجز: مسار وحجم وصيغة.</summary>
public sealed record ExportResult(string FilePath, long SizeBytes, string Format);
