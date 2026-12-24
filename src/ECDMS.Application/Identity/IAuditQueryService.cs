namespace ECDMS.Application.Identity;

/// <summary>
/// عقد قراءة سجل التدقيق (docs/phase-0/06 شاشة 17 و08 «التدقيق»): جدول قراءة
/// فقط خلف <c>audit.view</c> بفلاتر (فعل/مستخدم/نطاق زمني) — الكتابة من قلم
/// التدقيق وحده (<see cref="IAuditWriter"/>) والجدول append-only على مستوى القاعدة.
/// التصدير خلف <c>audit.export</c> (شاشة المدقق فقط).
/// </summary>
public interface IAuditQueryService
{
    /// <summary>صفحات سجل التدقيق بفلاتر — الأحدث أولاً، والحد الأقصى للصفحة 500.</summary>
    Task<IReadOnlyList<AuditLogView>> QueryAsync(
        Guid actorUserId,
        AuditLogFilter filter,
        CancellationToken cancellationToken = default);
}

/// <summary>فلاتر استعلام التدقيق — كلها اختيارية وتُركّب كـAND.</summary>
public sealed record AuditLogFilter(
    string? ActionContains = null,
    string? UsernameContains = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    int Limit = 100)
{
    /// <summary>سقف الصفحة: 1..500 — لا سحب الجدول كاملاً إلى الواجهة.</summary>
    public int EffectiveLimit => Math.Clamp(Limit, 1, 500);
}

/// <summary>صفحة سجل تدقيق للعرض — الفعل والمنفّذ والكيان والسبب ولقطتا قبل/بعد.</summary>
public sealed record AuditLogView(
    Guid Id,
    DateTimeOffset At,
    Guid? UserId,
    string? Username,
    string Action,
    string? EntityType,
    string? EntityId,
    string? BeforeJson,
    string? AfterJson,
    string? Reason);
