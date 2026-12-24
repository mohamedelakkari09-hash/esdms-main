namespace ECDMS.Application.Identity;

/// <summary>سبب فشل الدخول — يُعرض للمستخدم برسالة عربية محددة (لا أخطاء تقنية).</summary>
public enum AuthFailureReason
{
    None,
    InvalidCredentials,
    InactiveAccount,
    AccountLocked,
    DatabaseUnavailable,
    InternalError,
}

/// <summary>نتيجة محاولة دخول — ناجحة بالمستخدم أو فاشلة بسبب معلن ورسالة عربية جاهزة.</summary>
public sealed record AuthResult(bool Success, AuthenticatedUser? User, AuthFailureReason Reason, string Message)
{
    public static AuthResult Ok(AuthenticatedUser user) =>
        new(true, user, AuthFailureReason.None, string.Empty);

    public static AuthResult Fail(AuthFailureReason reason, string message) =>
        new(false, null, reason, message);
}
