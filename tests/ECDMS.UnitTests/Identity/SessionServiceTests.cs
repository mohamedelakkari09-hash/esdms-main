using ECDMS.Application.Identity;
using FluentAssertions;
using Xunit;

namespace ECDMS.UnitTests.Identity;

/// <summary>
/// اختبارات حالة الجلسة: دخول، وضع عرض، خروج، وتجديد الخمول — بمزوّد هوية وهمي
/// (طبقة التطبيق لا تمسّ قاعدة البيانات، فتُختبر بلا PostgreSQL).
/// </summary>
public sealed class SessionServiceTests
{
    private static AuthenticatedUser SampleUser(string token = "session-token") => new(
        Guid.NewGuid(),
        "admin.user",
        "مسؤول الاختبار",
        ["sys_admin"],
        ["user.manage", "refdata.manage"],
        token,
        DateTimeOffset.UtcNow.AddMinutes(30));

    private sealed class FakeIdentityProvider : IIdentityProvider
    {
        public bool IsAvailable { get; set; } = true;

        public string UnavailableReason { get; set; } = string.Empty;

        public AuthResult AuthenticateResult { get; set; } = AuthResult.Ok(SampleUser());

        public AuthenticatedUser? ValidateResult { get; set; } = SampleUser();

        public Exception? LogoutException { get; set; }

        public int AuthenticateCalls { get; private set; }

        public int ValidateCalls { get; private set; }

        public int LogoutCalls { get; private set; }

        public Task<AuthResult> AuthenticateAsync(
            string username, string password, CancellationToken cancellationToken = default)
        {
            AuthenticateCalls++;
            return Task.FromResult(AuthenticateResult);
        }

        public Task<AuthenticatedUser?> ValidateSessionAsync(
            string sessionToken, CancellationToken cancellationToken = default)
        {
            ValidateCalls++;
            return Task.FromResult(ValidateResult);
        }

        public Task LogoutAsync(
            Guid userId, string sessionToken, CancellationToken cancellationToken = default)
        {
            LogoutCalls++;
            if (LogoutException is not null)
            {
                throw LogoutException;
            }

            return Task.CompletedTask;
        }
    }

    private static SessionService CreateService(FakeIdentityProvider provider) => new(provider);

    [Fact]
    public async Task SignIn_success_stores_session_and_raises_event()
    {
        var provider = new FakeIdentityProvider();
        var service = CreateService(provider);
        SessionStateChangedEventArgs? captured = null;
        service.StateChanged += (_, e) => captured = e;

        var result = await service.SignInAsync("admin.user", "Passw0rd!2026");

        result.Success.Should().BeTrue();
        service.IsSignedIn.Should().BeTrue();
        service.IsDemoMode.Should().BeFalse();
        service.Current.Should().NotBeNull();
        service.Current!.Permissions.Should().Contain("user.manage");
        captured.Should().NotBeNull();
        captured!.User.Should().Be(service.Current);
        captured.IsDemoMode.Should().BeFalse();
    }

    [Fact]
    public async Task SignIn_failure_keeps_session_empty_and_does_not_clear_demo_mode()
    {
        var provider = new FakeIdentityProvider
        {
            AuthenticateResult = AuthResult.Fail(
                AuthFailureReason.InvalidCredentials, "اسم المستخدم أو كلمة المرور غير صحيحة."),
        };
        var service = CreateService(provider);
        service.EnterDemoMode();

        var result = await service.SignInAsync("admin.user", "wrong");

        result.Success.Should().BeFalse();
        result.Message.Should().Contain("غير صحيحة");
        service.Current.Should().BeNull();
        service.IsDemoMode.Should().BeTrue("وضع العرض لا يُمحى إلا بدخول ناجح");
    }

    [Fact]
    public async Task SignIn_when_provider_unavailable_reports_database_without_calling_it()
    {
        var provider = new FakeIdentityProvider
        {
            IsAvailable = false,
            UnavailableReason = "قاعدة البيانات غير مهيأة — راجع مسؤول النظام قبل محاولة الدخول.",
        };
        var service = CreateService(provider);

        var result = await service.SignInAsync("admin.user", "Passw0rd!2026");

        result.Success.Should().BeFalse();
        result.Reason.Should().Be(AuthFailureReason.DatabaseUnavailable);
        result.Message.Should().Contain("غير مهيأة");
        provider.AuthenticateCalls.Should().Be(0, "لا استدعاء لمزوّد معطّل — لا إيهام بمحاولة");
    }

    [Fact]
    public async Task SignIn_after_demo_replaces_demo_with_real_session()
    {
        var provider = new FakeIdentityProvider();
        var service = CreateService(provider);
        service.EnterDemoMode();

        await service.SignInAsync("admin.user", "Passw0rd!2026");

        service.IsDemoMode.Should().BeFalse();
        service.IsSignedIn.Should().BeTrue();
    }

    [Fact]
    public async Task SignOut_clears_state_and_calls_provider()
    {
        var provider = new FakeIdentityProvider();
        var service = CreateService(provider);
        await service.SignInAsync("admin.user", "Passw0rd!2026");

        await service.SignOutAsync();

        service.Current.Should().BeNull();
        service.IsSignedIn.Should().BeFalse();
        provider.LogoutCalls.Should().Be(1);
    }

    [Fact]
    public async Task SignOut_clears_local_state_even_when_provider_logout_fails()
    {
        var provider = new FakeIdentityProvider
        {
            LogoutException = new InvalidOperationException("قاعدة البيانات غير متاحة"),
        };
        var service = CreateService(provider);
        await service.SignInAsync("admin.user", "Passw0rd!2026");

        var act = async () => await service.SignOutAsync();

        (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("قاعدة البيانات غير متاحة");
        service.Current.Should().BeNull("الخروج المحلي مؤكد قبل محاولة تسجيل الإلغاء — الفشل يصعد لا يُبتلع");
        service.IsDemoMode.Should().BeFalse();
    }

    [Fact]
    public async Task SignOut_in_demo_mode_clears_demo_without_calling_provider()
    {
        var provider = new FakeIdentityProvider();
        var service = CreateService(provider);
        service.EnterDemoMode();

        await service.SignOutAsync();

        service.IsDemoMode.Should().BeFalse();
        provider.LogoutCalls.Should().Be(0, "لا جلسة تُلغى إن لم تكن هناك جلسة");
    }

    [Fact]
    public async Task KeepAlive_refreshes_session_when_provider_still_valid()
    {
        var refreshed = SampleUser("session-token") with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30) };
        var provider = new FakeIdentityProvider { ValidateResult = refreshed };
        var service = CreateService(provider);
        await service.SignInAsync("admin.user", "Passw0rd!2026");

        var alive = await service.KeepAliveAsync();

        alive.Should().BeTrue();
        service.IsSignedIn.Should().BeTrue();
        service.Current!.ExpiresAt.Should().Be(refreshed.ExpiresAt);
        provider.ValidateCalls.Should().Be(1);
    }

    [Fact]
    public async Task KeepAlive_clears_session_when_provider_reports_expiry()
    {
        var provider = new FakeIdentityProvider { ValidateResult = null };
        var service = CreateService(provider);
        await service.SignInAsync("admin.user", "Passw0rd!2026");

        var alive = await service.KeepAliveAsync();

        alive.Should().BeFalse();
        service.Current.Should().BeNull("انتهاء الجلسة يمحو الحالة بدل إبقاء جلسة ميتة");
        service.IsDemoMode.Should().BeFalse();
    }

    [Fact]
    public async Task KeepAlive_without_session_returns_false_and_skips_provider()
    {
        var provider = new FakeIdentityProvider();
        var service = CreateService(provider);

        var alive = await service.KeepAliveAsync();

        alive.Should().BeFalse();
        provider.ValidateCalls.Should().Be(0);
    }
}
