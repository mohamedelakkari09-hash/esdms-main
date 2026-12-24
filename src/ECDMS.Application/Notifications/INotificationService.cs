namespace ECDMS.Application.Notifications;

/// <summary>
/// عقد صندوق الإشعارات داخل التطبيق (D-09 — لا إرسال خارجي في V1): قراءة الصندوق
/// وعدّاد غير المقروء وتعليم القراءة، وتوليد تنبيهات التأخر للمهام المستحقة
/// (توليد مشتق idempotent — لا يُنشأ تنبيه مكرَّر لنفس المهمة مهما قُرئ).
/// كل عمليات الصندوق خلف <c>notif.view</c> ومقتصرة على صندوق المستخدم نفسه.
/// </summary>
public interface INotificationService
{
    /// <summary>صندوق المستخدم — غير المقروء أولاً ثم الأحدث خلف <c>notif.view</c>.</summary>
    Task<IReadOnlyList<NotificationView>> GetInboxAsync(
        Guid actorUserId,
        bool unreadOnly = false,
        CancellationToken cancellationToken = default);

    /// <summary>عدّاد غير المقروء لمستخدم (للوحة والشريط) خلف <c>notif.view</c>.</summary>
    Task<int> GetUnreadCountAsync(
        Guid actorUserId,
        Guid userId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// توليد تنبيهات تأخر المهام المستحقة (من إعداد <c>alerts.overdue_hours</c>)
    /// خلف <c>notif.view</c> — عددها = عدد التنبيهات المُنشأة الآن (0 إذا كانت كلها موجودة).
    /// </summary>
    Task<int> GenerateOverdueAlertsAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>تعليم إشعاراً مقروءاً — يُرفض إشعار خارج صندوق المستخدم.</summary>
    Task MarkReadAsync(
        Guid actorUserId,
        Guid notificationId,
        CancellationToken cancellationToken = default);

    /// <summary>تعليم كل صندوق المستخدم مقروءاً.</summary>
    Task MarkAllReadAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}

/// <summary>صورة إشعار للعرض — النوع والنص ورابط الحادث/المهمة المرتبطين إن وُجدوا.</summary>
public sealed record NotificationView(
    Guid Id,
    string Type,
    string Title,
    string? Body,
    Guid? IncidentId,
    string? IncidentReference,
    Guid? TaskId,
    string? TaskReference,
    bool IsRead,
    DateTimeOffset CreatedAt);
