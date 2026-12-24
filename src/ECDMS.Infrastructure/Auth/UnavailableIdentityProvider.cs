using ECDMS.Application.Identity;

namespace ECDMS.Infrastructure.Auth;

/// <summary>
/// مزوّد معطّل حين لا تُهيَّأ سلسلة اتصال قاعدة البيانات (قرار D-05):
/// يصرّح بالسبب بدل الإيهام بوجود مصادقة.
/// </summary>
public sealed class UnavailableIdentityProvider(string reason) : IIdentityProvider
{
    public bool IsAvailable => false;

    public string UnavailableReason => reason;

    public Task<AuthResult> AuthenticateAsync(string username, string password, CancellationToken cancellationToken = default)
        => Task.FromResult(AuthResult.Fail(
            AuthFailureReason.DatabaseUnavailable,
            "تعذّر تسجيل الدخول: قاعدة البيانات غير مهيأة في هذه النسخة. " + reason));

    public Task<AuthenticatedUser?> ValidateSessionAsync(string sessionToken, CancellationToken cancellationToken = default)
        => Task.FromResult<AuthenticatedUser?>(null);

    public Task LogoutAsync(Guid userId, string sessionToken, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
