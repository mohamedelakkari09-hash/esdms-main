using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «استيراد الموارد» — استيراد جماعي للمخزون الأولي من ملف Excel/CSV.
/// يحلّل الملف إلى نص CSV ويستدعي <see cref="IResourceService.BulkImportAsync"/>
/// خلف صلاحية <c>resource.manage</c>. الصفوف المعطوبة تُسجَّل أخطاؤها دون إسقاط الدفعة.
/// </summary>
public sealed partial class ResourceImportViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ImportFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1401, "ResourceImportFailed"),
            "Resource import failed: {File}");

    private readonly IResourceService _resources;
    private readonly ISessionService _session;
    private readonly ILogger<ResourceImportViewModel> _logger;

    public ResourceImportViewModel(
        IResourceService resources,
        ISessionService session,
        ILogger<ResourceImportViewModel> logger)
    {
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.ResourceImport;

    public override string Title => "استيراد الموارد";

    [ObservableProperty]
    private string selectedFile = string.Empty;

    [ObservableProperty]
    private string importPreview = string.Empty;

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var fileDialog = new OpenFileDialog
            {
                Title = "اختر ملف استيراد الموارد",
                Filter = "ملفات CSV وExcel (*.csv;*.xlsx)|*.csv;*.xlsx|ملفات CSV (*.csv)|*.csv|ملفات Excel (*.xlsx)|*.xlsx",
                Multiselect = false,
            };

            if (fileDialog.ShowDialog() != true)
            {
                return;
            }

            SelectedFile = fileDialog.FileName;

            var csvContent = ReadFileAsCsv(SelectedFile);
            if (string.IsNullOrWhiteSpace(csvContent))
            {
                SetError("الملف فارغ أو لا يحتوي على بيانات قابلة للاستيراد.");
                return;
            }

            ImportPreview = csvContent.Length > 500 ? csvContent[..500] + "..." : csvContent;

            var result = await _resources.BulkImportAsync(actor.Id, csvContent);

            var sb = new StringBuilder();
            sb.AppendLine($"تم استيراد {result.ImportedCount} مورد.");
            if (result.SkippedCount > 0)
            {
                sb.AppendLine($"تخطي {result.SkippedCount} صف (ترويسة/فارغ).");
            }
            if (result.FailedCount > 0)
            {
                sb.AppendLine($"فشل {result.FailedCount} صف:");
                foreach (var err in result.Errors)
                {
                    sb.AppendLine($" - {err}");
                }
            }

            StatusMessage = sb.ToString();

            if (result.FailedCount > 0)
            {
                SetError($"اكتمل الاستيراد مع {result.FailedCount} خطأ — راجع التفاصيل أعلاه.");
            }
            else
            {
                SetError(string.Empty);
            }
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ImportFailedLog(_logger, SelectedFile, ex);
            SetError("تعذّر استيراد الموارد — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BrowseFile()
    {
        var fileDialog = new OpenFileDialog
        {
            Title = "اختر ملف استيراد الموارد",
            Filter = "ملفات CSV وExcel (*.csv;*.xlsx)|*.csv;*.xlsx|ملفات CSV (*.csv)|*.csv|ملفات Excel (*.xlsx)|*.xlsx",
            Multiselect = false,
        };

        if (fileDialog.ShowDialog() == true)
        {
            SelectedFile = fileDialog.FileName;
            ImportPreview = string.Empty;
            StatusMessage = string.Empty;
            ErrorMessage = string.Empty;
            BlockedMessage = string.Empty;
        }
    }

    private static string ReadFileAsCsv(string filePath)
    {
        var ext = System.IO.Path.GetExtension(filePath).ToLowerInvariant();

        if (ext == ".csv")
        {
            return System.IO.File.ReadAllText(filePath, Encoding.UTF8);
        }

        if (ext == ".xlsx")
        {
            return XlsxToCsv(filePath);
        }

        throw new NotSupportedException($"نوع الملف غير مدعوم: {ext}");
    }

    private static string XlsxToCsv(string filePath)
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook(filePath);
        var ws = workbook.Worksheets.First();
        var sb = new StringBuilder();

        foreach (var row in ws.RowsUsed())
        {
            var cells = row.CellsUsed().Select(c => EscapeCsvCell(Convert.ToString(c.Value, CultureInfo.InvariantCulture) ?? string.Empty));
            sb.AppendLine(string.Join(",", cells));
        }

        return sb.ToString();
    }

    private static string EscapeCsvCell(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }

    private AuthenticatedUser? RequireActor()
    {
        if (_session.Current is { } actor)
        {
            return actor;
        }

        SetBlocked(_session.IsDemoMode
            ? "وضع العرض: استيراد الموارد متاح لحساب مصادَق عليه بصلاحية resource.manage فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية إدارة الموارد.");
        return null;
    }
}
