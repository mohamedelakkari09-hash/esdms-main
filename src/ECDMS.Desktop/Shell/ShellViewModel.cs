using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Desktop.Configuration;
using ECDMS.Desktop.Navigation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ECDMS.Desktop.Shell;

/// <summary>
/// نواة الإطار العام: الشريط العلوي، القائمة الجانبية (16 مساراً من 18 شاشة)، عنوان الشاشة الحالية،
/// وحالة الهوية الفعلية من <see cref="ISessionService"/> — لا نص جامد ولا ادّعاء (قاعدة 19).
/// تجديد الجلسة يعمل كل خمس دقائق (سياسة الخمول D-12): انتهاء الجلسة يعيد للدخول برسالة صريحة.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private static readonly Action<ILogger, Exception?> SignOutPersistFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1101, "SignOutPersistFailed"),
            "Session closed locally but logout could not be recorded in the database");

    private static readonly Action<ILogger, Exception?> KeepAliveFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1102, "KeepAliveFailed"),
            "Session keep-alive check failed");

    private readonly INavigationService _navigation;
    private readonly ISessionService _session;
    private readonly AppStatus _status;
    private readonly ILogger<ShellViewModel> _logger;
    private readonly DispatcherTimer _keepAliveTimer;

    public ShellViewModel(
        INavigationService navigation,
        ISessionService session,
        IOptions<AppOptions> options,
        AppStatus status,
        ILogger<ShellViewModel> logger)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        ArgumentNullException.ThrowIfNull(options);
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var app = options.Value;
        ApplicationShortName = string.IsNullOrWhiteSpace(app.ShortName) ? app.Name : app.ShortName;
        ApplicationFullName = app.Name;
        Organization = app.Organization;
        EnvironmentLabel = app.Environment;
        ConnectionStatus = _status.ConnectionLabel;
        VersionLabel = $"{typeof(ShellViewModel).Assembly.GetName().Version?.ToString(3) ?? "0.1.0"} — المرحلة الثانية: قاعدة البيانات والمصادقة";

        MenuItems = new ObservableCollection<NavItemViewModel>(
            ScreenRoutes.Sidebar.Select(route =>
            {
                var (title, icon) = RouteCatalog.Describe(route);
                return new NavItemViewModel(route, title, icon);
            }));

        _navigation.Navigated += OnNavigated;
        _session.StateChanged += OnSessionStateChanged;
        UpdateIdentityLabels();

        _keepAliveTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        _keepAliveTimer.Tick += OnKeepAliveTick;
        _keepAliveTimer.Start();
    }

    public string ApplicationShortName { get; }

    public string ApplicationFullName { get; }

    public string Organization { get; }

    public string EnvironmentLabel { get; }

    /// <summary>حالة قاعدة البيانات — من جذر التكوين بعد تهيئة الإقلاع، صريحة في الحالتين.</summary>
    public string ConnectionStatus { get; }

    public string VersionLabel { get; }

    public ObservableCollection<NavItemViewModel> MenuItems { get; }

    [ObservableProperty]
    private IScreenViewModel? current;

    [ObservableProperty]
    private string screenTitle = "تسجيل الدخول";

    /// <summary>دخل المستخدم واجهة العمل (ليست شاشة الدخول).</summary>
    [ObservableProperty]
    private bool isEntered;

    [ObservableProperty]
    private bool isShellVisible;

    [ObservableProperty]
    private bool isLoginVisible = true;

    [ObservableProperty]
    private string userLabel = "زائر — لم يُسجَّل الدخول";

    /// <summary>حالة المصادقة الحالية — مبنية على الجلسة الفعلية لا على نص ثابت.</summary>
    [ObservableProperty]
    private string authStateLabel = "المصادقة: لم يُسجَّل الدخول";

    /// <summary>تنبيه إجراء مؤقت (خروج/جلسة منتهية) يُعرض في شريط الحالة ويُمحى لاحقاً.</summary>
    [ObservableProperty]
    private string? notice;

    /// <summary>أمر التنقل من القائمة الجانبية (مسار دائم متحقق منه).</summary>
    [RelayCommand]
    private void Navigate(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return;
        }

        _navigation.Navigate(route);
    }

    /// <summary>تسجيل الخروج: الجلسة تُلغى على المزوّد ثم يُعاد للشاشة الأولى.</summary>
    [RelayCommand]
    private async Task SignOutAsync()
    {
        try
        {
            Notice = null;
            await _session.SignOutAsync();
        }
        catch (Exception ex)
        {
            // الحالة المحلية ممحوّة أصلاً؛ نبقي صراحاً بشأن ما تعذّر تسجيله.
            SignOutPersistFailedLog(_logger, ex);
            Notice = "أُغلقت الجلسة محلياً، لكن تعذّر تسجيل الخروج في قاعدة البيانات — راجع سجل الأخطاء.";
        }

        _navigation.Navigate(ScreenRoutes.Login);
    }

    private void OnNavigated(object? sender, NavigationEventArgs e)
    {
        Current = e.Screen;
        ScreenTitle = e.Screen.Title;
        IsEntered = e.Route != ScreenRoutes.Login;
        IsShellVisible = IsEntered;
        IsLoginVisible = !IsEntered;
        UpdateIdentityLabels();

        // شاشة تفاصيل الحادث فرعية من سجل الحوادث: نُظلّل المسار الأب في القائمة.
        var activeRoute = e.Route == ScreenRoutes.IncidentDetail ? ScreenRoutes.Incidents : e.Route;
        foreach (var item in MenuItems)
        {
            item.IsCurrent = string.Equals(item.Route, activeRoute, StringComparison.Ordinal);
        }
    }

    private void OnSessionStateChanged(object? sender, SessionStateChangedEventArgs e) => UpdateIdentityLabels();

    /// <summary>يبني نصوص الهوية من حالة الجلسة وحدها — لا شاشة تفترض معرفة الحالة.</summary>
    private void UpdateIdentityLabels()
    {
        if (_session.Current is { } user)
        {
            AuthStateLabel = user.ExpiresAt > DateTimeOffset.UtcNow
                ? "مصادقة محلية مفعّلة — جلسة سارية"
                : "مصادقة محلية — جلسة منتهية بانتظار التجديد";
            UserLabel = user.Roles.Count > 0
                ? $"{user.FullName} ({string.Join("، ", user.Roles)})"
                : $"{user.FullName} (بلا أدوار)";
            return;
        }

        if (_session.IsDemoMode)
        {
            AuthStateLabel = "وضع العرض — بلا مصادقة";
            UserLabel = "وضع العرض — بلا صلاحيات";
            return;
        }

        AuthStateLabel = "المصادقة: لم يُسجَّل الدخول";
        UserLabel = "زائر — لم يُسجَّل الدخول";
    }

    /// <summary>تجديد الخمول الدوري (D-12): الجلسة تُنيّض أو تُمحى برسالة صريحة.</summary>
    private async void OnKeepAliveTick(object? sender, EventArgs e)
    {
        if (_session.Current is null)
        {
            return;
        }

        try
        {
            if (!await _session.KeepAliveAsync())
            {
                Notice = "انتهت مهلة الجلسة (الخمول 30 دقيقة) — سجّل الدخول مجدداً.";
                _navigation.Navigate(ScreenRoutes.Login);
            }
        }
        catch (Exception ex)
        {
            // عجز التجديد لا يُسقط الجلسة صامتاً: تنبيه معلن ويبقى الدخول قائماً حتى تنتهي مهلته.
            KeepAliveFailedLog(_logger, ex);
            Notice = "تعذّر تجديد الجلسة — تحقق من الاتصال بقاعدة البيانات.";
        }
    }
}
