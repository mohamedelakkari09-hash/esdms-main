using ECDMS.Application.Notifications;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;

namespace ECDMS.Infrastructure.Notifications;

/// <summary>
/// قناة الإشعارات داخل التطبيق (D-09): V1 لا إرسال خارجي إطلاقاً — الإشعار يُكتب
/// في جدول <c>notifications</c> ويظهر في صندوق المستخدم. لا صلاحيات هنا: القناة
/// آلية تسليم تُستدعى من خدمات فرضت صلاحياتها بنفسها (بلوغ الإسناد مثلاً).
/// </summary>
public sealed class InAppNotificationChannel : INotificationChannel
{
    private readonly EcdmsDbContext _dbContext;

    public InAppNotificationChannel(EcdmsDbContext dbContext)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
    }

    /// <summary>كود القناة الثابت في V1 — يظهر في سجل الإرسال وشاشة الإعدادات.</summary>
    public string Code => "inapp";

    public async Task PublishAsync(NotificationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.UserId == Guid.Empty)
        {
            throw new ArgumentException("مستقبِل الإشعار مطلوب.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new ArgumentException("عنوان الإشعار مطلوب.", nameof(request));
        }

        _dbContext.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = request.UserId,
            Type = request.Type.Trim(),
            Title = request.Title.Trim(),
            Body = string.IsNullOrWhiteSpace(request.Body) ? null : request.Body.Trim(),
            IncidentId = request.IncidentId,
            TaskId = request.TaskId,
            IsRead = false,
            CreatedAt = DateTimeOffset.UtcNow,
        });

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
