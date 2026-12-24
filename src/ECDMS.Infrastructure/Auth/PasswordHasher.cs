using System.Security.Cryptography;

namespace ECDMS.Infrastructure.Auth;

/// <summary>
/// تجزئة كلمات المرور — PBKDF2-SHA256 بصيغة مُصدّرة وفق docs/phase-0/07 (بند 7):
/// <c>PBKDF2-SHA256$&lt;iterations&gt;$&lt;saltB64&gt;$&lt;hashB64&gt;</c>.
/// المقارنة بزمن ثابت؛ إعادة التجزئة تلقائية عند ارتفاع عدد التكرارات لاحقاً.
/// </summary>
public static class PasswordHasher
{
    public const string Scheme = "PBKDF2-SHA256";
    public const int Iterations = 100_000;
    private const int SaltSizeBytes = 16;
    private const int KeySizeBytes = 32;

    /// <summary>يجزّئ كلمة المرور إلى صيغة مُصدّرة جديدة (ملح عشوائي 128-بت).</summary>
    public static string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySizeBytes);

        return $"{Scheme}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    /// <summary>يتحقق من كلمة المرور مقابل الصيغة المخزَّنة — أي صيغة تالفة = فشل صريح.</summary>
    public static bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(storedHash))
        {
            return false;
        }

        var parts = storedHash.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], Scheme, StringComparison.Ordinal))
        {
            return false;
        }

        if (!int.TryParse(parts[1], out var iterations) || iterations <= 0)
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>هل الصيغة المخزَّنة أقدم من الإعداد الحالي (تستدعي إعادة تجزئة عند الدخول)؟</summary>
    public static bool NeedsRehash(string storedHash)
    {
        var parts = storedHash.Split('$');
        return parts.Length != 4
            || !string.Equals(parts[0], Scheme, StringComparison.Ordinal)
            || !int.TryParse(parts[1], out var iterations)
            || iterations < Iterations;
    }
}
