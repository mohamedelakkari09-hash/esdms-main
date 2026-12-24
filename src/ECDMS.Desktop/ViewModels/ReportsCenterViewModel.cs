using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Reports;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Desktop.Views.Dialogs;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «مركز البلاغات» — دورة البلاغ كاملة خلف <see cref="IReportService"/>: استقبال بنموذج
/// من القواعد الفعلية (أنواع/قنوات من القاعدة)، مراجعة واستكمال، قرار قبول/رفض بسبب،
/// وتحويل إلى حادث — مع لوحة نظائر تُقترح عند الإنشاء ولا تمنع التسجيل (T-17).
/// غياب الصلاحية رسالة صريحة في قسمها لا إسكات الشاشة (نمط إدارة المستخدمين).
/// </summary>
public sealed partial class ReportsCenterViewModel : BaseViewModel
{
    private static readonly Action<ILogger, Exception?> LoadFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1301, "ReportsLoadFailed"),
            "Failed to load reports center data");

    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1302, "ReportActionFailed"),
            "Report action failed: {Action}");

    private readonly IReportService _reports;
    private readonly ISessionService _session;
    private readonly ILogger<ReportsCenterViewModel> _logger;

    public ReportsCenterViewModel(
        IReportService reports,
        ISessionService session,
        ILogger<ReportsCenterViewModel> logger)
    {
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.ReportsCenter;

    public override string Title => "مركز البلاغات";

    public ObservableCollection<ReportRow> Reports { get; } = [];

    public ObservableCollection<IncidentTypeOption> TypeOptions { get; } = [];

    public ObservableCollection<ChannelOption> ChannelOptions { get; } = [];

    /// <summary>نظائر محتملة بعد آخر إنشاء — اقتراح معلن لا منع صامت.</summary>
    public ObservableCollection<ReportRow> SimilarReports { get; } = [];

    /// <summary>خيارات الخطورة لنموذج التحويل (أسماء عربية من الوثيقة 04).</summary>
    public IReadOnlyList<SeverityOption> SeverityOptions { get; } =
    [
        new(SeverityLevel.Critical, "طارئ"),
        new(SeverityLevel.High, "عاجل"),
        new(SeverityLevel.Medium, "متوسط"),
        new(SeverityLevel.Low, "منخفض"),
    ];

    /// <summary>إظهار زر «بدء المراجعة» — فقط للبلاغات الجديدة (Received).</summary>
    public bool CanStartReview => SelectedReport?.Report.VerificationStatus == ReportVerificationStatus.Received;

    /// <summary>إظهار زر «اعتماد التحقق» — فقط للبلاغات قيد المراجعة (UnderReview).</summary>
    public bool CanVerify => SelectedReport?.Report.VerificationStatus == ReportVerificationStatus.UnderReview;

    /// <summary>إظهار زر «طلب استكمال» — فقط للبلاغات قيد المراجعة (UnderReview).</summary>
    public bool CanRequestMoreInfo => SelectedReport?.Report.VerificationStatus == ReportVerificationStatus.UnderReview;

    /// <summary>إظهار زر «استكمال المعلومات» — فقط للبلاغات بحاجة استكمال (NeedMoreInfo).</summary>
    public bool CanCompleteInfo => SelectedReport?.Report.VerificationStatus == ReportVerificationStatus.NeedMoreInfo;

    /// <summary>إظهار زر «رفض البلاغ» — للبلاغات قيد المراجعة أو المتحقق منها (UnderReview, Verified).</summary>
    public bool CanReject => SelectedReport?.Report.VerificationStatus is ReportVerificationStatus.UnderReview or ReportVerificationStatus.Verified;

    /// <summary>إظهار قسم التحويل إلى حادث — فقط للبلاغات متحققة (Verified).</summary>
    public bool CanConvert => SelectedReport?.Report.VerificationStatus == ReportVerificationStatus.Verified;

    partial void OnSelectedReportChanged(ReportRow? value)
    {
        OnPropertyChanged(nameof(CanStartReview));
        OnPropertyChanged(nameof(CanVerify));
        OnPropertyChanged(nameof(CanRequestMoreInfo));
        OnPropertyChanged(nameof(CanCompleteInfo));
        OnPropertyChanged(nameof(CanReject));
        OnPropertyChanged(nameof(CanConvert));
        OnPropertyChanged(nameof(CanLinkToIncident));
    }

    [ObservableProperty]
    private ReportRow? selectedReport;

    /// <summary>سبب تعذّر قسم الإنشاء (لا report.create) — منفصل عن رسالة الشاشة.</summary>
    [ObservableProperty]
    private string createBlockedMessage = string.Empty;

    // نموذج الإنشاء.
    [ObservableProperty]
    private string newChannel = "Phone";

    [ObservableProperty]
    private Guid? newTypeId;

    [ObservableProperty]
    private string newReporterName = string.Empty;

    [ObservableProperty]
    private string newReporterContact = string.Empty;

    [ObservableProperty]
    private string newDescription = string.Empty;

    [ObservableProperty]
    private string newAddress = string.Empty;

    [ObservableProperty]
    private string newLat = string.Empty;

    [ObservableProperty]
    private string newLon = string.Empty;

    // تحويل إلى حادث.
    [ObservableProperty]
    private string convertTitle = string.Empty;

    [ObservableProperty]
    private SeverityLevel convertSeverity = SeverityLevel.Medium;

    // ربط بحادث موجود.
    [ObservableProperty]
    private string linkIncidentReference = string.Empty;

    /// <summary>إظهار قسم ربط البلاغ بحادث موجود — فقط للبلاغات متحققة (Verified) وغير مرتبطة بحادث.</summary>
    public bool CanLinkToIncident => SelectedReport?.Report.VerificationStatus == ReportVerificationStatus.Verified
        && string.IsNullOrWhiteSpace(SelectedReport?.Report.IncidentReferenceNo);

    // أسباب الإجراءات.
    [ObservableProperty]
    private string moreInfoReason = string.Empty;

    [ObservableProperty]
    private string rejectReason = string.Empty;

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ClearMessages();
        SimilarReports.Clear();

        var actor = _session.Current;
        if (actor is null)
        {
            SetBlocked(_session.IsDemoMode
                ? "وضع العرض: مركز البلاغات متاح لحساب مصادَق عليه بصلاحيات البلاغات فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض البلاغات.");
            return;
        }

        IsBusy = true;
        try
        {
            var reports = await _reports.ListAsync(actor.Id);

            Reports.Clear();
            foreach (var report in reports)
            {
                Reports.Add(ReportRow.From(report));
            }

            SetBlocked(string.Empty);
            await LoadFormOptionsAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            LoadFailedLog(_logger, ex);
            SetError("تعذّر تحميل البلاغات — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>خيارات النموذج بصلاحية منفصلة — غيابها رسالة في قسم الإنشاء وحده.</summary>
    private async Task LoadFormOptionsAsync(Guid actorId)
    {
        try
        {
            var options = await _reports.GetFormOptionsAsync(actorId);

            TypeOptions.Clear();
            foreach (var type in options.Types)
            {
                TypeOptions.Add(type);
            }

            ChannelOptions.Clear();
            foreach (var channel in options.Channels)
            {
                ChannelOptions.Add(channel);
            }

            NewTypeId ??= TypeOptions.FirstOrDefault()?.Id;
            CreateBlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            CreateBlockedMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task CreateReportAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        SimilarReports.Clear();

        if (NewTypeId is not Guid typeId)
        {
            SetError("اختر نوع الأزمة أولاً — بلا نوع لا يكتمل التحقق (قيد T-01).");
            return;
        }

        if (!TryParseCoordinate(NewLat, out var lat) || !TryParseCoordinate(NewLon, out var lon))
        {
            SetError("الإحداثيات رقم عشري بنقطة (مثال: 32.881234) أو اترك الحقل فارغاً.");
            return;
        }

        IsBusy = true;
        try
        {
            var result = await _reports.CreateAsync(
                actor.Id,
                new CreateReportRequest(
                    NewChannel,
                    NullIfBlank(NewReporterName),
                    NullIfBlank(NewReporterContact),
                    typeId,
                    NewDescription,
                    NullIfBlank(NewAddress),
                    lat,
                    lon));

            SetStatus($"أُنشئ البلاغ «{result.Report.ReferenceNo}» وسُجِّل في التدقيق.");
            NewReporterName = string.Empty;
            NewReporterContact = string.Empty;
            NewDescription = string.Empty;
            NewAddress = string.Empty;
            NewLat = string.Empty;
            NewLon = string.Empty;

            // T-17: النظائر تظهر كاقتراح — والقرار (تجاهل/ربط لاحقاً) بيد المشغّل.
            foreach (var similar in result.SimilarReports)
            {
                SimilarReports.Add(ReportRow.From(similar));
            }

            await ReloadReportsOnlyAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            CreateBlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "report.create", ex);
            SetError("تعذّر إنشاء البلاغ — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task StartReviewAsync() =>
        await RunOnSelectedAsync(
            "report.review",
            report => _reports.StartReviewAsync(CurrentActor()!.Id, report.Id),
            "المراجعة");

    [RelayCommand]
    private async Task RequestMoreInfoAsync() =>
        await RunOnSelectedAsync(
            "report.review",
            report => _reports.RequestMoreInfoAsync(CurrentActor()!.Id, report.Id, MoreInfoReason),
            "طلب الاستكمال",
            clearReason: () => MoreInfoReason = string.Empty);

    [RelayCommand]
    private async Task CompleteInfoAsync() =>
        await RunOnSelectedAsync(
            "report.edit",
            report => _reports.CompleteInfoAsync(CurrentActor()!.Id, report.Id, null),
            "استكمال المعلومات");

    [RelayCommand]
    private async Task VerifyAsync() =>
        await RunOnSelectedAsync(
            "report.verify",
            report => _reports.DecideAsync(CurrentActor()!.Id, report.Id, ReportDecision.Verified, null),
            "اعتماد التحقق");

    [RelayCommand]
    private async Task RejectAsync()
    {
        if (SelectedReport is null)
        {
            return;
        }

        if (!ConfirmDialog.Ask("تأكيد رفض البلاغ",
            $"هل أنت متأكد من رفض البلاغ «{SelectedReport.Report.ReferenceNo}»؟",
            detail: "الرفض لا يمكن التراجع عنه بعد التنفيذ."))
        {
            return;
        }

        await RunOnSelectedAsync(
            "report.verify",
            report => _reports.DecideAsync(
                CurrentActor()!.Id, report.Id, ReportDecision.Rejected, RejectReason),
            "رفض البلاغ",
            clearReason: () => RejectReason = string.Empty);
    }

    [RelayCommand]
    private async Task ConvertAsync()
    {
        if (SelectedReport is null)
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
            var updated = await _reports.ConvertToIncidentAsync(
                actor.Id,
                SelectedReport.Report.Id,
                new ConvertReportRequest(ConvertTitle, ConvertSeverity, null, null, null, null));

            SetStatus($"حُوِّل البلاغ إلى الحادث «{updated.IncidentReferenceNo}» — الرابط Converted مدوَّن.");
            ConvertTitle = string.Empty;
            await ReloadReportsOnlyAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
catch (Exception ex)
            {
                ActionFailedLog(_logger, "report.convert", ex);
                SetError("تعذّر تحويل البلاغ — راجع سجل الأخطاء.");
            }
            finally
            {
                IsBusy = false;
            }
        }

    [RelayCommand]
    private async Task LinkToIncidentAsync()
    {
        if (SelectedReport is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(LinkIncidentReference))
        {
            SetError("أدخل رقم الحادث المرجعي للربط.");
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
            var linked = await _reports.LinkToIncidentByReferenceAsync(
                actor.Id, LinkIncidentReference.Trim(), SelectedReport.Report.Id);

            SetStatus($"رُبط البلاغ «{linked.ReferenceNo}» بالحادث «{linked.IncidentReferenceNo}» — الرابط مدوَّن.");
            LinkIncidentReference = string.Empty;
            await ReloadReportsOnlyAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "report.link", ex);
            SetError("تعذّر ربط البلاغ — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>يُنفّذ إجراءً على البلاغ المحدّد ثم يعيد تحميل القائمة — نمط موحّد.</summary>
    private async Task RunOnSelectedAsync(
        string permission,
        Func<ReportView, Task<ReportView>> action,
        string label,
        Action? clearReason = null)
    {
        if (SelectedReport is null)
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
            var updated = await action(SelectedReport.Report);
            SetStatus($"اكتمل إجراء «{label}» على البلاغ {updated.ReferenceNo} وسُجِّل في التدقيق.");
            clearReason?.Invoke();
            await ReloadReportsOnlyAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, permission, ex);
            SetError($"تعذّر تنفيذ إجراء «{label}» — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private AuthenticatedUser? CurrentActor() => _session.Current;

    private async Task ReloadReportsOnlyAsync(Guid actorId)
    {
        var selectedId = SelectedReport?.Report.Id;
        var reports = await _reports.ListAsync(actorId);

        Reports.Clear();
        foreach (var report in reports)
        {
            Reports.Add(ReportRow.From(report));
        }

        SelectedReport = selectedId is { } id ? Reports.FirstOrDefault(r => r.Report.Id == id) : null;
    }

    private AuthenticatedUser? RequireActor()
    {
        if (_session.Current is { } actor)
        {
            return actor;
        }

        SetBlocked(_session.IsDemoMode
            ? "وضع العرض: إجراءات البلاغات متاحة لحساب مصادَق عليه بصلاحيات report.* فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحيات البلاغات.");
        return null;
    }

    private static bool TryParseCoordinate(string text, out decimal? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (decimal.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            value = parsed;
            return true;
        }

        return false;
    }

    private static string? NullIfBlank(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>صف بلاغ مع الحالة بالعربية لعرض الجدول (النص العربي يبقى في الواجهة لا في السجلات).</summary>
public sealed record ReportRow(ReportView Report, string StatusAr)
{
    public string ReferenceNo => Report.ReferenceNo;

    public string Description => Report.Description;

    public string TypeName => Report.TypeName ?? "—";

    public string ReceivedLabel => Report.ReceivedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string? IncidentReferenceNo => Report.IncidentReferenceNo;

    public static ReportRow From(ReportView report) =>
        new(report, report.VerificationStatus switch
        {
            ReportVerificationStatus.Received => "جديد",
            ReportVerificationStatus.UnderReview => "قيد المراجعة",
            ReportVerificationStatus.NeedMoreInfo => "بحاجة إلى استكمال",
            ReportVerificationStatus.Verified => "متحقق منه",
            ReportVerificationStatus.Rejected => "مرفوض",
            ReportVerificationStatus.Linked => "مرتبط بحادث",
            _ => report.VerificationStatus.ToString(),
        });
}

/// <summary>خيار خطورة (قيمة + تسمية عربية) لقوائم الاختيار.</summary>
public sealed record SeverityOption(SeverityLevel Value, string Label);
