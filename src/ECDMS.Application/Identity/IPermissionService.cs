namespace ECDMS.Application.Identity;

/// <summary>
/// عقد فرض الصلاحيات — كل خدمة تبدأ بـ<see cref="EnsureAsync"/>؛ الفشل استثناء
/// يُترجم لرسالة عربية ويُسجَّل في audit_logs (قواعد الفرض في docs/phase-0/08 قسم د).
/// إخفاء عناصر الواجهة تحسين بصري فقط — هذا العقد هو الضمانة.
/// </summary>
public interface IPermissionService
{
    /// <summary>أكواد الصلاحيات الممنوحة للمستخدم عبر أدواره (بدون تكرار).</summary>
    Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>هل يملك المستخدم الصلاحية؟ (فحص صامت لقرارات العرض).</summary>
    Task<bool> HasAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default);

    /// <summary>
    /// يضمن الصلاحية وإلا رمى <see cref="ForbiddenException"/>؛ كل رفض يُسجَّل في audit_logs
    /// باسم المستخدم والصلاحية المطلوبة.
    /// </summary>
    Task EnsureAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default);
}
