using ECDMS.Domain.Common;

namespace ECDMS.Application.Administration;

/// <summary>
/// سياسة بيانات الدخول — قواعد نقية بلا اعتماديات تُشترك فيها طبقة البيانات والواجهة،
/// فتُختبر مرة في اختبارات الوحدة ولا تتكرر عند كل استدعاء.
/// تنفيذ المرحلة الثانية الموثّق في سجل المرحلة: قاعدة V1 مصغّرة لا تُقدّم كقرار phase-0.
/// </summary>
public static class CredentialsPolicy
{
    public const int MinUsernameLength = 3;

    public const int MaxUsernameLength = 32;

    public const int MinPasswordLength = 10;

    public const int MaxPasswordLength = 128;

    /// <summary>يُوحّد الاسم (إزالة مسافات + أحرف صغيرة) قبل التخزين أو المطابقة.</summary>
    public static string NormalizeUsername(string? username) =>
        (username ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>هل الاسم الموحّد صالح؟ (لاتيني/رقمي مع . _ - يبدأ بحرف أو رقم).</summary>
    public static bool IsValidUsername(string normalizedUsername)
    {
        if (normalizedUsername.Length is < MinUsernameLength or > MaxUsernameLength)
        {
            return false;
        }

        if (!char.IsAsciiLetterOrDigit(normalizedUsername[0]))
        {
            return false;
        }

        return normalizedUsername.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
    }

    /// <summary>يشترط حرفين (أي لغة) ورقماً واحداً على الأقل، بلا مسافات على الأطراف.</summary>
    public static bool IsValidPassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            return false;
        }

        var trimmed = password.Trim();
        if (trimmed.Length is < MinPasswordLength or > MaxPasswordLength)
        {
            return false;
        }

        if (!string.Equals(trimmed, password, StringComparison.Ordinal))
        {
            return false; // مسافات على الأطراف = خطأ إملائي شائع؛ تُرفض صراحة لا تصمت
        }

        var hasLetter = password.Any(char.IsLetter);
        var hasDigit = password.Any(char.IsAsciiDigit);
        return hasLetter && hasDigit;
    }

    /// <summary>يرمي رسالة عربية محددة إن كان الاسم غير صالحاً.</summary>
    public static void EnsureValidUsername(string? username)
    {
        var normalized = NormalizeUsername(username);
        if (IsValidUsername(normalized))
        {
            return;
        }

        throw new DomainException(
            $"اسم المستخدم غير صالح: من {MinUsernameLength} إلى {MaxUsernameLength} رمزاً لاتينياً " +
            "(أحرف وأرقام و . _ -) ويبدأ بحرف أو رقم.");
    }

    /// <summary>يرمي رسالة عربية محددة إن كانت كلمة المرور غير صالحة.</summary>
    public static void EnsureValidPassword(string? password)
    {
        if (IsValidPassword(password))
        {
            return;
        }

        throw new DomainException(
            $"كلمة المرور غير صالحة: من {MinPasswordLength} إلى {MaxPasswordLength} حرفاً " +
            "تحتوي حروفاً ورقماً على الأقل، بلا مسافات في طرفيها.");
    }
}
