using ECDMS.Application.Identity;

namespace ECDMS.Infrastructure.Auth;

/// <summary>
/// خدمة صلاحيات معطّلة بلا قاعدة بيانات: تنكرّ كل شيء برسالة صريحة —
/// لا إغفال فحوصات يُوهم بأنه اجتياز (الفرض الصارم أولاً).
/// </summary>
public sealed class UnavailablePermissionService(string reason) : IPermissionService
{
    public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    public Task<bool> HasAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task EnsureAsync(Guid userId, string permissionCode, CancellationToken cancellationToken = default)
        => throw new ForbiddenException(
            permissionCode,
            $"لا يمكن التحقق من الصلاحية '{permissionCode}': قاعدة البيانات غير مهيأة. {reason}");
}
