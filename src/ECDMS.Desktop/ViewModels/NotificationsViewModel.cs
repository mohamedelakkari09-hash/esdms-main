using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Notifications;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «الإشعارات» — صندوق داخل التطبيق فقط (قرار D-09): غير المقروء أولاً، وفتح
/// الشاشة يولّد تنبيهات تأخر المهام المستحقة (توليد مشتق idempotent من إعداد
/// <c>alerts.overdue_hours</c> — لا تنبيه مكرر لنفس المهمة). تعليم القراءة يمسّ
/// صندوق المستخدم وحده خلف <c>notif.view</c>، والإشعار المرتبط بحادث يُفتح منه.
/// لا SMTP ولا SMS في V1 — القناة الوحيدة <c>inapp</c>.
/// </summary>
public sealed partial class NotificationsViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1360, "NotificationsActionFailed"),
            "Notifications screen action failed: {Action}");

    private readonly INotificationService _notifications;
    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly ILogger<NotificationsViewModel> _logger;

    public NotificationsViewModel(
        INotificationService notifications,
        ISessionService session,
        INavigationService navigation,
        ILogger<NotificationsViewModel> logger)
    {
        _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Notifications;

    public override string Title => "الإشعارات";

    public ObservableCollection<NotificationItem> Items { get; } = [];

    [ObservableProperty]
    private NotificationItem? selectedItem;

    /// <summary>تصفية: غير المقروء فقط — يتغيّر التحميل تلقائياً عند التبديل.</summary>
    [ObservableProperty]
    private bool unreadOnly;

    [ObservableProperty]
    private int unreadCount;

    partial void OnUnreadOnlyChanged(bool value) => _ = LoadAsync();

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
            // توليد تنبيهات التأخر أولاً (مشتق idempotent) ثم قراءة الصندوق وعدّاده.
            var generated = await _notifications.GenerateOverdueAlertsAsync(actor.Id);
            var inbox = await _notifications.GetInboxAsync(actor.Id, UnreadOnly);
            UnreadCount = await _notifications.GetUnreadCountAsync(actor.Id, actor.Id);

            var previous = SelectedItem?.Id;
            Items.Clear();
            foreach (var notification in inbox)
            {
                Items.Add(NotificationItem.From(notification));
            }

            SelectedItem = previous is { } id
                ? Items.FirstOrDefault(i => i.Id == id)
                : Items.FirstOrDefault();

            BlockedMessage = string.Empty;
            if (generated > 0)
            {
                StatusMessage = $"وُلِّدت {generated} تنبيهات تأخر جديدة من المهام المستحقة (عتبة alerts.overdue_hours).";
            }
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "inbox.load", ex);
            ErrorMessage = "تعذّر تحميل الإشعارات — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task MarkReadAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedItem is null)
        {
            if (actor is not null && SelectedItem is null)
            {
                ErrorMessage = "اختر إشعاراً من الصندوق أولاً.";
            }

            return;
        }

        ErrorMessage = string.Empty;
        IsBusy = true;

        try
        {
            await _notifications.MarkReadAsync(actor.Id, SelectedItem.Id);
            StatusMessage = "عُلِّم الإشعار المحدَّد كمقروء.";
            await ReloadPreservingSelectionAsync(actor.Id);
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
            ActionFailedLog(_logger, "inbox.mark_read", ex);
            ErrorMessage = "تعذّر تعليم الإشعار كمقروء — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task MarkAllReadAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        IsBusy = true;

        try
        {
            await _notifications.MarkAllReadAsync(actor.Id);
            StatusMessage = "عُلِّمت كل إشعارات صندوقك كمقروءة.";
            await ReloadPreservingSelectionAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "inbox.mark_all_read", ex);
            ErrorMessage = "تعذّر تعليم الكل كمقروء — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>فتح سياق الإشعار: حادثه إن وُصفق بمسار التفاصيل الفرعي.</summary>
    [RelayCommand]
    private void OpenContext()
    {
        if (SelectedItem?.IncidentId is not { } incidentId)
        {
            ErrorMessage = "هذا الإشعار لا يرتبط بحادث — افتحه من شاشته الخاصة.";
            return;
        }

        ErrorMessage = string.Empty;
        _navigation.Navigate(ScreenRoutes.IncidentDetail, incidentId);
    }

    private async Task ReloadPreservingSelectionAsync(Guid actorId)
    {
        var previous = SelectedItem?.Id;
        var inbox = await _notifications.GetInboxAsync(actorId, UnreadOnly);
        UnreadCount = await _notifications.GetUnreadCountAsync(actorId, actorId);

        Items.Clear();
        foreach (var notification in inbox)
        {
            Items.Add(NotificationItem.From(notification));
        }

        SelectedItem = previous is { } id
            ? Items.FirstOrDefault(i => i.Id == id)
            : Items.FirstOrDefault();
        BlockedMessage = string.Empty;
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: صندوق الإشعارات متاح لحساب مصادَق عليه بصلاحية notif.view فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الإشعارات.";
        return null;
    }
}

/// <summary>صف إشعار للعرض — النوع مترجم والنص والوقت والسياق المرتبط.</summary>
public sealed record NotificationItem(
    Guid Id,
    string Type,
    string Title,
    string? Body,
    Guid? IncidentId,
    string? IncidentReference,
    Guid? TaskId,
    string? TaskReference,
    bool IsRead,
    DateTimeOffset CreatedAt)
{
    public static NotificationItem From(NotificationView view) =>
        new(
            view.Id, view.Type, view.Title, view.Body,
            view.IncidentId, view.IncidentReference,
            view.TaskId, view.TaskReference,
            view.IsRead, view.CreatedAt);

    /// <summary>نوع مترجم عربي — القيم المعروفة أولاً ثم الكود الخام كشفّ أمان.</summary>
    public string TypeAr => Type switch
    {
        "task.assigned" => "تكليف بمهمة",
        "task.overdue" => "تأخر مهمة",
        "incident.status_changed" => "تغيير حالة حادث",
        _ => Type,
    };

    public string StateLabel => IsRead ? "مقروء" : "غير مقروء";

    public string TimeLabel => CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string ContextLabel => IncidentReference is not null
        ? $"حادث {IncidentReference}"
        : TaskReference is not null
            ? $"مهمة {TaskReference}"
            : "بلا سياق مرتبط";

    public bool HasIncident => IncidentId is not null;

    public string BodyLabel => string.IsNullOrWhiteSpace(Body) ? "بلا نص تفصيلي." : Body;
}
