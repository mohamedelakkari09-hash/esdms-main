using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Reports;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «التقارير» — كتالوج تقارير قائمة (لا مصمم مرئي): اختيار تقرير وفترة، معاينة
/// من استعلام حيّ، ثم تصدير PDF (QuestPDF) أو Excel (ClosedXML) من الكيان المبني
/// نفسه — فلا تختلف أرقام الملف عن المعاينة (T-16). الرفض بصلاحيات التقرير
/// يظهر كما تبلّغه الخدمة، والتصدير خلف <c>report_gen.export</c> ونافذة حفظ حقيقية.
/// </summary>
public sealed partial class ReportsViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1380, "ReportsActionFailed"),
            "Reports screen action failed: {Action}");

    private readonly IReportGenerationService _reports;
    private readonly ISessionService _session;
    private readonly ILogger<ReportsViewModel> _logger;

    private GeneratedReport? _builtReport;

    public ReportsViewModel(
        IReportGenerationService reports,
        ISessionService session,
        ILogger<ReportsViewModel> logger)
    {
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Reports;

    public override string Title => "التقارير";

    public ObservableCollection<ReportDefinition> Definitions { get; } = [];

    public ObservableCollection<ReportMetric> Metrics { get; } = [];

    public ObservableCollection<string> Headers { get; } = [];

    public ObservableCollection<string[]> Rows { get; } = [];

    [ObservableProperty]
    private ReportDefinition? selectedDefinition;

    [ObservableProperty]
    private DateTime? fromDate = DateTime.Today.AddDays(-30);

    [ObservableProperty]
    private DateTime? toDate = DateTime.Today;

    [ObservableProperty]
    private string builtLabel = "لم يُبنَ تقرير بعد — اختر تقريراً وفترة ثم اضغط «بناء المعاينة».";

    /// <summary>عدد أعمدة الجدول — يُربَط بـUniformGrid في العرض.</summary>
    public int ColumnCount => Headers.Count;

    /// <summary>هل للمعاينة صفوف؟ (رسالة «لا سجلات» بدل جدول فارغ صامت).</summary>
    [ObservableProperty]
    private bool hasRows;

    /// <summary>بُني تقرير فعلياً — يُظهر جدول المعاينة وأزرار التصدير.</summary>
    [ObservableProperty]
    private bool hasPreview;

    [RelayCommand]
    private async Task LoadAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var definitions = await _reports.ListDefinitionsAsync(actor.Id);
            // الكتالوج يتغير فقط هنا — أي معاينة سابقة تبقى صالحة مادام الاختيار والفترة كما هما.

            Definitions.Clear();
            foreach (var definition in definitions)
            {
                Definitions.Add(definition);
            }

            SelectedDefinition ??= Definitions.FirstOrDefault();
            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "definitions.load", ex);
            ErrorMessage = "تعذّر تحميل كتالوج التقارير — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BuildAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        if (SelectedDefinition is null)
        {
            ErrorMessage = "اختر تقريراً من الكتالوج أولاً.";
            return;
        }

        if (FromDate is not { } from || ToDate is not { } until)
        {
            ErrorMessage = "حدّد بداية ونهاية الفترة (تاريخين) لبناء التقرير.";
            return;
        }

        if (from > until)
        {
            ErrorMessage = "بداية الفترة تتجاوز نهايتها — راجع التاريخين.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var report = await _reports.BuildAsync(
                actor.Id,
                SelectedDefinition.Key,
                new DateTimeOffset(from),
                new DateTimeOffset(until.AddDays(1).AddTicks(-1)));

            _builtReport = report;

            Metrics.Clear();
            foreach (var metric in report.Metrics)
            {
                Metrics.Add(metric);
            }

            Headers.Clear();
            foreach (var header in report.ColumnHeaders)
            {
                Headers.Add(header);
            }

            Rows.Clear();
            foreach (var row in report.Rows)
            {
                Rows.Add([.. row]);
            }

            HasRows = Rows.Count > 0;
            HasPreview = true;
            OnPropertyChanged(nameof(ColumnCount));

            BuiltLabel = $"حُدِّثت المعاينة: {report.TitleAr} — {report.Rows.Count} سطر "
                + $"(توليد {report.GeneratedAt.ToLocalTime():HH:mm:ss})";
            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "report.build", ex);
            ErrorMessage = "تعذّر بناء التقرير — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task ExportPdfAsync() => ExportAsync("PDF", "ملف PDF (*.pdf)|*.pdf", ".pdf");

    [RelayCommand]
    private Task ExportExcelAsync() => ExportAsync("Excel", "ملف Excel (*.xlsx)|*.xlsx", ".xlsx");

    private async Task ExportAsync(string format, string filter, string extension)
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        if (!TryGetBuiltReport(out var report))
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = $"{report.Key}_{report.From:yyyyMMdd}_{report.To:yyyyMMdd}{extension}",
        };

        if (dialog.ShowDialog() != true)
        {
            return; // ألغى المستخدم الحفظ — لا رسالة خطأ وهمية.
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var result = format == "PDF"
                ? await _reports.ExportPdfAsync(actor.Id, report, dialog.FileName)
                : await _reports.ExportExcelAsync(actor.Id, report, dialog.FileName);

            StatusMessage = $"صُدِّر {format}: {result.FilePath} "
                + $"({result.SizeBytes:N0} بايت) — أرقامه من نفس استعلام المعاينة (T-16).";
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, $"report.export_{format}", ex);
            ErrorMessage = $"تعذّر التصدير إلى {format} — تحقق من مسار الحفظ ثم أعد المحاولة.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// التقرير المبني مقبول للتصدير فقط إن بقي مطابقاً للاختيار والفترة الحاليتين —
    /// تغيير أيٍّ منه بلا إعادة بناء = رسالة صريحة لا ملف قديم بصيغة جديدة.
    /// </summary>
    private bool TryGetBuiltReport(out GeneratedReport report)
    {
        report = null!;

        if (_builtReport is null)
        {
            ErrorMessage = "لا يوجد تقرير مبني — اختر تقريراً وفترة ثم اضغط «بناء المعاينة».";
            return false;
        }

        if (SelectedDefinition is null
            || !string.Equals(_builtReport.Key, SelectedDefinition.Key, StringComparison.Ordinal))
        {
            ErrorMessage = "تغيّر التقرير المحدَّد عن المعاينة المبنية — أعد بناء المعاينة قبل التصدير.";
            return false;
        }

        if (FromDate is not { } from || ToDate is not { } until)
        {
            ErrorMessage = "الفترة غير مكتملة — حدّد التاريخين ثم أعد بناء المعاينة.";
            return false;
        }

        var expectedFrom = new DateTimeOffset(from);
        var expectedUntil = new DateTimeOffset(until.AddDays(1).AddTicks(-1));
        if (_builtReport.From != expectedFrom || _builtReport.To != expectedUntil)
        {
            ErrorMessage = "تغيّرت الفترة عن المعاينة المبنية — أعد بناء المعاينة قبل التصدير.";
            return false;
        }

        report = _builtReport;
        return true;
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: التقارير متاحة لحساب مصادَق عليه بصلاحية report_gen.view."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض التقارير.";
        return null;
    }
}
