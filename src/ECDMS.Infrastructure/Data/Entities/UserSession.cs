namespace ECDMS.Infrastructure.Data.Entities;

/// <summary>
/// جلسة دخول — docs/phase-0/07 (user_sessions): يُخزَّن بصمة SHA-256 للرمز لا الرمز نفسه،
/// مع انتهاء صلاحية وجدولة إلغاء (سياسة الجلسات D-12: خمول 30 دقيقة).
/// </summary>
public sealed class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public User? User { get; set; }

    /// <summary>بصمة SHA-256 (Base64) للرمز — الرمز الأصلي لا يُخزَّن أبداً.</summary>
    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>آخر نشاط — يُحدَّث مع كل استعلام لتنفيذ مهلة الخمول.</summary>
    public DateTimeOffset LastSeenAt { get; set; }

    public bool IsActive => RevokedAt is null && DateTimeOffset.UtcNow < ExpiresAt;
}
