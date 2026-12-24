namespace ECDMS.Application.Identity;

/// <summary>
/// عقد مزوّد الهوية — قرار D-10: التنفيذ الحالي حسابات محلية (PBKDF2-SHA256)،
/// وبناء التطبيق خلف هذا العقد ليرتبط Active Directory لاحقاً دون تغيير المستهلكين.
/// </summary>
public interface IIdentityProvider
{
    /// <summary>هل المزوّد جاهز للاستخدام (قاعدة البيانات مهيأة)؟</summary>
    bool IsAvailable { get; }

    /// <summary>سبب عدم الجاهزية — يُعرض صراحةً في شاشة الدخول.</summary>
    string UnavailableReason { get; }

    /// <summary>يصادق اسم المستخدم وكلمة المرور وينشئ جلسة، أو يفشل بسبب معلن.</summary>
    Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken cancellationToken = default);

    /// <summary>يتحقق من رمز جلسة قائم ويُنيّض مهلته (سياسة الخمول D-12)، أو يعيد null.</summary>
    Task<AuthenticatedUser?> ValidateSessionAsync(string sessionToken, CancellationToken cancellationToken = default);

    /// <summary>يُلغي جلسة (تسجيل خروج) — الإلغاء مسجّل في سجل التدقيق.</summary>
    Task LogoutAsync(Guid userId, string sessionToken, CancellationToken cancellationToken = default);
}
