namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// مستخدم النظام — docs/phase-0/07 (جدول users): فريد_username، قفل بعد 5 محاولات 15 دقيقة،
/// وpassword_hash بصيغة مُصدّرة PBKDF2-SHA256 (لا نص واضح).
/// </summary>
public sealed class User
{
    public Guid Id { get; set; }

    /// <summary>اسم المستخدم — يُخزَّن موحّد الحروف الصغري ويكون فريداً.</summary>
    public string Username { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;

    public Guid? DepartmentId { get; set; }

    public Department? Department { get; set; }

    /// <summary>صيغة مُصدّرة: <c>PBKDF2-SHA256$&lt;iterations&gt;$&lt;saltB64&gt;$&lt;hashB64&gt;</c>.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>مفتاح API الخاص بالمستخدم للمصادقة على نقاط النهاية الخارجية (اختياري، فريد إن وُجد).</summary>
    public string? ApiKey { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>محاولات دخول فاشلة متتالية — يُصفَّر عند نجاح الدخول.</summary>
    public int FailedAttempts { get; set; }

    /// <summary>موعد انتهاء القفل — بعد 5 محاولات فاشلة يُقفل 15 دقيقة.</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    /// <summary>سجل تجريبي يُحذف دفعة واحدة بـ<c>DELETE … WHERE is_demo = true</c>.</summary>
    public bool IsDemo { get; set; }

    public bool IsArchived { get; set; }

    public List<UserRole> UserRoles { get; set; } = [];

    public List<UserSession> Sessions { get; set; } = [];
}
