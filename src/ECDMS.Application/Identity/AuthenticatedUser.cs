namespace ECDMS.Application.Identity;

/// <summary>
/// نتيجة دخول ناجح — تحمل الجلسة والصلاحيات الممنوحة في نفخة واحدة
/// لتفادي استعلامات متكررة أثناء الجلسة.
/// </summary>
public sealed record AuthenticatedUser(
    Guid Id,
    string Username,
    string FullName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    string SessionToken,
    DateTimeOffset ExpiresAt)
{
    public bool HasPermission(string permissionCode) =>
        Permissions.Contains(permissionCode, StringComparer.Ordinal);
}
