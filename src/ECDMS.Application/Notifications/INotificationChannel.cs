namespace ECDMS.Application.Notifications;

/// <summary>
/// قناة إرسال إشعار — قرار D-09: V1 داخل التطبيق فقط، والبناء خلف هذا العقد
/// حتى يفتح التوسّع (بريد SMTP / SMS) لاحقاً دون تعديل المستدعيين.
/// الاستدعاء من داخل الخدمات بعد نجاح المعاملة وخلف صلاحياتها — القناة نفسها
/// آلية تسليم لا بوابة تفويض.
/// </summary>
public interface INotificationChannel
{
    /// <summary>كود القناة (<c>inapp</c> في V1) — يظهر في سجل الإرسال.</summary>
    string Code { get; }

    /// <summary>تسليم الإشعار للمستقبِل داخل التطبيق.</summary>
    Task PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// طلب إشعار موجَّه: نوع وعنوان ونص اختياريان ورابط اختياري بحادث أو مهمة
/// (معرّفان فارغان معاً مسموحان — إشعار عام بلا سياق).
/// </summary>
public sealed record NotificationRequest(
    Guid UserId,
    string Type,
    string Title,
    string? Body,
    Guid? IncidentId = null,
    Guid? TaskId = null);
