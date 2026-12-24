namespace ECDMS.Application.Administration;

/// <summary>
/// عقد إدارة المستخدمين والأدوار (وثائق phase-0/08 قسم د — صلاحية <c>user.manage</c>):
/// كل عملية — قراءة أو كتابة — تبدأ بفرض الصلاحية باسم المنفّذ، وكل تغيير يُدوَّن في التدقيق
/// بلا أي مادة كلمة مرور إطلاقاً (متطلب 11).
/// </summary>
public interface IUserAdminService
{
    /// <summary>قائمة المستخدمين بأدوارهم وحالة القفل — تتطلب <c>user.manage</c>.</summary>
    Task<IReadOnlyList<UserSummary>> GetUsersAsync(Guid actorId, CancellationToken cancellationToken = default);

    /// <summary>الأدوار المتاحة مع عدد صلاحياتها ومُحعليها — لشاشات الإسناد.</summary>
    Task<IReadOnlyList<RoleOption>> GetRolesAsync(Guid actorId, CancellationToken cancellationToken = default);

    /// <summary>ينشئ مستخدماً جديداً بعد التحقق من سياسة الاسم والكلمة ومن عدم تكرار الاسم.</summary>
    Task<UserSummary> CreateUserAsync(Guid actorId, CreateUserRequest request, CancellationToken cancellationToken = default);

    /// <summary>يفعّل أو يعطّل حساباً — مع منع تعطيل آخر مسؤول نظام نشط (حماية إقفال ذاتي).</summary>
    Task<UserSummary> SetActiveAsync(Guid actorId, Guid userId, bool active, string? reason, CancellationToken cancellationToken = default);

    /// <summary>يستبدل أدوار مستخدم بقائمة أدوار متحقّقة منها — الحماية نفسها لآخر sys_admin.</summary>
    Task<UserSummary> SetRolesAsync(Guid actorId, Guid userId, IReadOnlyList<string> roleCodes, CancellationToken cancellationToken = default);

    /// <summary>يلغي قفل الحساب ويصفّر عدّاد المحاولات الفاشلة.</summary>
    Task<UserSummary> UnlockAsync(Guid actorId, Guid userId, string? reason, CancellationToken cancellationToken = default);

    /// <summary>يعيد ضبط كلمة المرور ويصفّر القفل — لا يُسجَّل أي أثر للكلمة الجديدة.</summary>
    Task<UserSummary> ResetPasswordAsync(Guid actorId, Guid userId, string newPassword, string? reason, CancellationToken cancellationToken = default);
}

/// <summary>صورة مستخدم للعرض — بلا أي مادة تجزئة (لا تجزئة ولا كلمة مرور في أي ناتج).</summary>
public sealed record UserSummary(
    Guid Id,
    string Username,
    string FullName,
    bool IsActive,
    bool IsArchived,
    IReadOnlyList<string> RoleCodes,
    int FailedAttempts,
    DateTimeOffset? LockedUntil,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset CreatedAt)
{
    /// <summary>الحساب مقفل الآن (قفل ساري) — لعرض تنبيه صريح في الشاشة.</summary>
    public bool IsLockedNow => LockedUntil is { } until && until > DateTimeOffset.UtcNow;

    /// <summary>نص آخر دخول جاهز للعرض — بلا اختراع تاريخ إن لم يدخل بعد.</summary>
    public string LastLoginLabel => LastLoginAt is { } at
        ? at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture)
        : "لم يُسجَّل دخول بعد";
}

/// <summary>دور متاح للإسناد: بياناته الأساسية وعدد صلاحياته ومُحعليه.</summary>
public sealed record RoleOption(
    string Code,
    string NameAr,
    bool IsSystem,
    int PermissionCount,
    int UserCount);

/// <summary>طلب إنشاء مستخدم — الاعتماديات تُتحقق في القاعدة والطبقة معاً.</summary>
public sealed record CreateUserRequest(
    string Username,
    string FullName,
    string Password,
    IReadOnlyList<string> RoleCodes);
