namespace ECDMS.Application.Identity;

/// <summary>
/// تنفيذ حالة الجلسة فوق <see cref="IIdentityProvider"/> — لا يمسّ قاعدة البيانات مباشرة،
/// فيبقى قابلاً للاختبار بوهمي المزوّد. الأخطاء التقنية تُترك لتصعد (لا ابتلاع صامت):
/// شاشة الدخول مسجّلة عندها تسجيل الخطأ ورسالة عربية عامة للمستخدم.
/// </summary>
public sealed class SessionService : ISessionService
{
    private readonly IIdentityProvider _identityProvider;
    private AuthenticatedUser? _current;
    private bool _isDemo;

    public SessionService(IIdentityProvider identityProvider)
    {
        _identityProvider = identityProvider ?? throw new ArgumentNullException(nameof(identityProvider));
    }

    public AuthenticatedUser? Current => _current;

    public bool IsDemoMode => _isDemo;

    public bool IsSignedIn => _current is not null;

    public event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    public async Task<AuthResult> SignInAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (!_identityProvider.IsAvailable)
        {
            return AuthResult.Fail(
                AuthFailureReason.DatabaseUnavailable,
                string.IsNullOrWhiteSpace(_identityProvider.UnavailableReason)
                    ? "قاعدة البيانات غير مهيأة — راجع مسؤول النظام قبل محاولة الدخول."
                    : _identityProvider.UnavailableReason);
        }

        var result = await _identityProvider.AuthenticateAsync(username, password, cancellationToken);

        if (result.Success && result.User is not null)
        {
            _current = result.User;
            _isDemo = false;
            RaiseStateChanged();
        }

        return result;
    }

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        var user = _current;

        // الحالة المحلية تُمحى أولاً: خروج ناجح محلياً حتى لو عجزت القاعدة عن تسجيل الإلغاء.
        _current = null;
        _isDemo = false;
        RaiseStateChanged();

        if (user is not null)
        {
            await _identityProvider.LogoutAsync(user.Id, user.SessionToken, cancellationToken);
        }
    }

    public void EnterDemoMode()
    {
        _current = null;
        _isDemo = true;
        RaiseStateChanged();
    }

    public async Task<bool> KeepAliveAsync(CancellationToken cancellationToken = default)
    {
        if (_current is null)
        {
            return false;
        }

        var refreshed = await _identityProvider.ValidateSessionAsync(_current.SessionToken, cancellationToken);

        if (refreshed is null)
        {
            _current = null;
            _isDemo = false;
            RaiseStateChanged();
            return false;
        }

        _current = refreshed;
        return true;
    }

    private void RaiseStateChanged() =>
        StateChanged?.Invoke(this, new SessionStateChangedEventArgs(_current, _isDemo));
}
