using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Desktop.Converters;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «سجل التدقيق» — قراءة فقط خلف <c>audit.view</c> (شاشة 17 في 06): الجدول
/// append-only على مستوى القاعدة ولا تعديل من هنا؛ الفلاتر (فعل/مستخدم/نطاق زمني)
/// تركّبها الخدمة كـAND والحد الأقصى للصفحة 500 — لا سحب الجدول كاملاً.
/// </summary>
public sealed partial class AuditViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1382, "AuditActionFailed"),
            "Audit screen action failed: {Action}");

    private readonly IAuditQueryService _audit;
    private readonly ISessionService _session;
    private readonly ILogger<AuditViewModel> _logger;

    public AuditViewModel(
        IAuditQueryService audit,
        ISessionService session,
        ILogger<AuditViewModel> logger)
    {
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Audit;

    public override string Title => "سجل التدقيق";

    public ObservableCollection<AuditRow> Rows { get; } = [];

    [ObservableProperty]
    private AuditRow? selectedRow;

    [ObservableProperty]
    private string actionFilter = string.Empty;

    [ObservableProperty]
    private string usernameFilter = string.Empty;

    [RelayCommand]
    private async Task SearchAsync()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            SetBlocked(_session.IsDemoMode
                ? "وضع العرض: سجل التدقيق متاح لحساب مصادَق عليه بصلاحية audit.view فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية audit.view.");
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var filter = new AuditLogFilter(
                string.IsNullOrWhiteSpace(ActionFilter) ? null : ActionFilter.Trim(),
                string.IsNullOrWhiteSpace(UsernameFilter) ? null : UsernameFilter.Trim(),
                null,
                null,
                Limit: 100);

            var results = await _audit.QueryAsync(actor.Id, filter);

            Rows.Clear();
            foreach (var row in results)
            {
                Rows.Add(AuditRow.From(row));
            }

            SetStatus($"نتائج هذه الصفحة: {Rows.Count} (بحد أقصى 100 — الأحدث أولاً).");
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "audit.query", ex);
            SetError("تعذّر استعلام سجل التدقيق — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>صف سجل تدقيق للعرض — الوقت والفعل والمنفّذ والكيان والسبب.</summary>
public sealed record AuditRow(
    Guid Id,
    DateTimeOffset At,
    string? Username,
    string Action,
    string? EntityType,
    string? EntityId,
    string? BeforeJson,
    string? AfterJson,
    string? Reason)
{
    public static AuditRow From(AuditLogView view) =>
        new(view.Id, view.At, view.Username, view.Action, view.EntityType,
            view.EntityId, view.BeforeJson, view.AfterJson, view.Reason);

    public string AtLabel => At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

    public string ActorLabel => string.IsNullOrWhiteSpace(Username) ? "ما قبل الدخول" : Username;

    public string EntityLabel => string.IsNullOrWhiteSpace(EntityType)
        ? "—"
        : $"{EntityType}{(string.IsNullOrWhiteSpace(EntityId) ? string.Empty : $" #{EntityId}")}";

    public string ReasonLabel => string.IsNullOrWhiteSpace(Reason) ? "—" : Reason;
}
