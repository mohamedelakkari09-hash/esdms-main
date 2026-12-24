using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Desktop.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// شاشة تسجيل الدخول المُفعَّلة (المرحلة الثانية): زر حقيقي يمرّ عبر
/// <see cref="ISessionService"/> إلى مصادقة محلية بجلسة، ورسائل الفشل عربية جاهزة من طبقة الهوية.
/// غياب القاعدة ليس سكوتاً: الزر معطّل بسبب ظاهر، والسبب يُعرض لا يُخفى.
/// وضع العرض يبقى خياراً صريحاً مكتوباً — دخول لا يُخلط بحساب حقيقي أبداً.
/// </summary>
public sealed partial class LoginViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> LoginAttemptLog =
        LoggerMessage.Define<string>(
            LogLevel.Information,
            new EventId(2102, "LoginAttempt"),
            "Login attempt from UI: user={UserName}");

    private static readonly Action<ILogger, string, string, Exception?> LoginFailedLog =
        LoggerMessage.Define<string, string>(
            LogLevel.Warning,
            new EventId(2103, "LoginFailed"),
            "Login failed from UI: reason={Reason}, message={Message}");

    private static readonly Action<ILogger, Exception?> LoginUnexpectedErrorLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(2101, "LoginUnexpectedError"),
            "Login attempt ended with an unexpected error");

    private readonly ISessionService _session;
    private readonly INavigationService _navigation;
    private readonly AppStatus _status;
    private readonly ILogger<LoginViewModel> _logger;

    public LoginViewModel(
        ISessionService session,
        INavigationService navigation,
        IOptions<AppOptions> options,
        AppStatus status,
        ILogger<LoginViewModel> logger)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        ArgumentNullException.ThrowIfNull(options);
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var app = options.Value;
        ApplicationName = app.Name;
        OrganizationName = app.Organization;
        LogoPath = app.LogoPath;
    }

    public override string Route => ScreenRoutes.Login;

    public override string Title => "تسجيل الدخول";

    public string ApplicationName { get; }

    public string OrganizationName { get; }

    /// <summary>مسار شعار المنظومة (من appsettings.json). null = استخدام الحرف "E" كشعار.</summary>
    public string? LogoPath { get; }

    /// <summary>هل القاعدة جاهزة للدخول؟ (زر الدخول يتوقف عليها — بسبب ظاهر لا مخفي).</summary>
    public bool IsLoginEnabled => _status.DatabaseReady;

    /// <summary>نص حالة الجاهزية — جاهز أو سبب المنع، يُعرض دائماً بصدق.</summary>
    public string DatabaseStateMessage =>
        _status.DatabaseReady
            ? "قاعدة البيانات متصلة: الترحيلات والبذر مطبّقان — يمكنك تسجيل الدخول."
            : _status.LoginBlockedReason;

    [ObservableProperty]
    private string username = string.Empty;

    [ObservableProperty]
    private string password = string.Empty;

    private bool CanLogin() => !IsBusy && _status.DatabaseReady;

    [RelayCommand(CanExecute = nameof(CanLogin))]
    private async Task LoginAsync()
    {
        ClearMessages();
        IsBusy = true;

        try
        {
            LoginAttemptLog(_logger, Username, null);
            var result = await _session.SignInAsync(Username, (Password ?? string.Empty));

            if (result.Success)
            {
                Password = string.Empty;
                SetStatus("تم تسجيل الدخول بنجاح.");
                _navigation.Navigate(ScreenRoutes.Dashboard);
                return;
            }

            LoginFailedLog(_logger, result.Reason.ToString(), result.Message, null);
            SetError(result.Message);
        }
        catch (Exception ex)
        {
            // نسجّل تقنياً كاملاً ونعرض للمستخدم رسالة عامة بلا تفاصيل ولا أسرار (متطلب 9).
            LoginUnexpectedErrorLog(_logger, ex);
            SetError(
                "تعذّر الاتصال بقاعدة البيانات أثناء محاولة الدخول. " +
                "أعد المحاولة لاحقاً أو راجع مسؤول النظام وسجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>دخول بوضع العرض — يُسجَّل كتجربة واجهة صريحة لا كتسجيل دخول ناجح.</summary>
    [RelayCommand]
    private void EnterDemo()
    {
        ClearMessages();
        _session.EnterDemoMode();
        _navigation.Navigate(ScreenRoutes.Dashboard);
    }
}
