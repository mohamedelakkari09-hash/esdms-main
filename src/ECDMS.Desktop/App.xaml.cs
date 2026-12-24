using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using ECDMS.Application.Administration;
using ECDMS.Application.Attachments;
using ECDMS.Application.Dashboard;
using ECDMS.Application.Geo;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Desktop.Configuration;
using ECDMS.Desktop.Navigation;
using ECDMS.Desktop.Shell;
using ECDMS.Desktop.ViewModels;
using ECDMS.Application.Incidents;
using ECDMS.Application.Notifications;
using ECDMS.Application.Operations;
using ECDMS.Application.Reports;
using ECDMS.Application.Risk;
using ECDMS.Infrastructure.Administration;
using ECDMS.Infrastructure.Dashboard;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Geo;
using ECDMS.Infrastructure.Incidents;
using ECDMS.Infrastructure.Notifications;
using ECDMS.Infrastructure.Operations;
using ECDMS.Infrastructure.Reports;
using ECDMS.Infrastructure.Risk;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Seed;
using ECDMS.Infrastructure.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace ECDMS.Desktop;

/// <summary>
/// Composition Root: يبني المضيف (DI + إعدادات + تسجيل)، يسجّل مسارات الشاشات، ويفتح النافذة.
/// لا يحتوي منطق أعمال — كل الوظائف عبر خدمات Application (ADR-002).
/// </summary>
// صياغة كاملة الاسم: الاسم البسيط Application يلتقط خطأً namespace ‏ECDMS.Application المجاور.
public partial class App : System.Windows.Application
{
    // نمط LoggerMessage المُصرَّف بدل استدعاءات الامتدادات (CA1848).
    private static readonly Action<ILogger, Exception?> ShellStartedLog =
        LoggerMessage.Define(
            LogLevel.Information,
            new EventId(1000, "ShellStarted"),
            "ECDMS Phase-1 shell started.");

    private static readonly Action<ILogger, Exception?> UnhandledUiExceptionLog =
        LoggerMessage.Define(
            LogLevel.Error,
            new EventId(1001, "UnhandledUiException"),
            "Unhandled UI exception");

    private static readonly Action<ILogger, int, int, bool, Exception?> DatabaseInitializedLog =
        LoggerMessage.Define<int, int, bool>(
            LogLevel.Information,
            new EventId(1002, "DatabaseInitialized"),
            "Database seed applied. Permissions added: {PermissionsAdded}, roles added: {RolesAdded}, bootstrap admin created: {BootstrapAdminCreated}");

    private static readonly Action<ILogger, Exception?> DatabaseInitFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1003, "DatabaseInitFailed"),
            "Database initialization skipped; login screen will report database state explicitly");

    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
                _host = BuildHost();

                var logger = _host.Services.GetRequiredService<ILoggerFactory>().CreateLogger<App>();

                var navigation = _host.Services.GetRequiredService<INavigationService>();
                RouteCatalog.RegisterAll(navigation, _host.Services);

                var window = _host.Services.GetRequiredService<MainWindow>();
                window.DataContext = _host.Services.GetRequiredService<ShellViewModel>();
                MainWindow = window;
                window.Show();
                window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Render);

                // Initialize database on background thread so UI remains responsive,
                // but wait for completion before navigating to login screen.
                await Task.Run(() => InitializeDatabaseAsync(logger));

                navigation.Navigate(ScreenRoutes.Login);

                ShellStartedLog(logger, null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "تعذّر تشغيل المنظومة. راجع مسؤول النظام وملفات السجل في مجلد logs.",
                "خطأ في التشغيل",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            File.WriteAllText(
                Path.Combine(AppContext.BaseDirectory, "startup-error.log"),
                $"{DateTimeOffset.Now:O}{Environment.NewLine}{ex}");
            Shutdown(1);
        }
    }

    private static IHost BuildHost()
    {
        var baseDirectory = AppContext.BaseDirectory;

        return Host.CreateDefaultBuilder()
            .UseContentRoot(baseDirectory)
            .ConfigureAppConfiguration((_, configuration) =>
            {
                // ملف إعدادات محلي خارج المستودع (قرار D-05) — اختياري ونُسخه غير مفعّل.
                configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
            })
            .ConfigureServices((context, services) =>
            {
                var logDirectory = context.Configuration["Logging:Directory"] ?? "logs";
                var minimumLevel = Enum.TryParse<LogEventLevel>(
                    context.Configuration["Logging:MinimumLevel"], ignoreCase: true, out var level)
                    ? level
                    : LogEventLevel.Information;

                services.AddEcdmsLogging(Path.Combine(baseDirectory, logDirectory), minimumLevel);

                services.Configure<AppOptions>(context.Configuration.GetSection("Application"));

                services.AddSingleton<INavigationService, NavigationService>();
                services.AddSingleton<ShellViewModel>();
                services.AddSingleton<MainWindow>();
                services.AddTransient<LoginViewModel>();
                services.AddTransient<UsersRolesViewModel>();
                services.AddTransient<ReferenceDataViewModel>();
                services.AddTransient<ReportsCenterViewModel>();
                services.AddTransient<IncidentsViewModel>();
                services.AddTransient<IncidentDetailViewModel>();
                services.AddTransient<CreateIncidentViewModel>();
                services.AddTransient<RiskViewModel>();

                // شاشات العمليات (المرحلة الرابعة): فرق وموارد ومهام وأضرار وخدمات.
                services.AddTransient<TeamsViewModel>();
                services.AddTransient<TasksViewModel>();
                services.AddTransient<DamagesViewModel>();
                services.AddTransient<ServicesViewModel>();

                // شاشة التنسيق (المرحلة الخامسة).
                services.AddTransient<CoordinationViewModel>();

                // سجل استخدام المورد (LW-03).
                services.AddTransient<ResourceUsageHistoryViewModel>();

                // خريطة الحوادث (المرحلة الخامسة) — Mapsui + MBTiles محلية (D-07).
                services.AddTransient<MapViewModel>();

                // شاشات المنصة (المرحلة السادسة): الإشعارات داخل التطبيق (D-09).
                services.AddTransient<NotificationsViewModel>();

                // لوحة القيادة (المرحلة السادسة): مؤشرات من DB لا نصوص ثابتة.
                services.AddTransient<DashboardViewModel>();

                // مركز التقارير (المرحلة السادسة): كتالوج + معاينة + تصدير PDF/Excel (D-08).
                services.AddTransient<ReportsViewModel>();

                // شاشتا المنصة الإداريتان (المرحلة السادسة): إعدادات وسجل تدقيق.
                services.AddTransient<SettingsViewModel>();
                services.AddTransient<AuditViewModel>();

                // حالة الإقلاع الفعلية (جاهزية القاعدة) — مصدر واحد لنص الحالة في الدخول والشريط.
                services.AddSingleton<AppStatus>();

                // قرار D-09: لا إرسال خارجي في V1 — بوابة معطّلة صراحة لا وهمية.
                services.AddSingleton<ECDMS.Contracts.Integration.IEmailGateway, ECDMS.Integrations.DisabledEmailGateway>();

                // قاعدة البيانات: نص اتصال من الإعدادات المحلية (قرار D-05) — غيابه إيقاف مبكر بشيء واضح.
                var connectionString = context.Configuration.GetConnectionString("Ecdms")
                    ?? throw new InvalidOperationException(
                        "مفقود ConnectionStrings:Ecdms في appsettings (انسخ appsettings.Local.example.json إلى appsettings.Local.json وعدّل الوصلة).");

                // مدة حياة Singleton: تطبيق سطح مكتب بواجهة واحدة وسلك تنفيذ واحد؛
                // يمنع تعطّد scoped داخل خدمات مسجّلة singleton (IIdentityProvider وغيره).
                services.AddDbContext<EcdmsDbContext>(
                    options => EcdmsDatabase.Configure(options, connectionString),
                    ServiceLifetime.Singleton,
                    ServiceLifetime.Singleton);

                // عقود الهوية والصلاحيات والتدقيق (docs/phase-0/08 قسم د) — التنفيذ المحلي V1.
                services.AddSingleton<IIdentityProvider, LocalIdentityProvider>();
                services.AddSingleton<IPermissionService, PermissionService>();
                services.AddSingleton<IAuditWriter, AuditWriter>();

                // حالة الجلسة (دخول/خروج/وضع العرض) — مصدر واحد لكل الشاشات.
                services.AddSingleton<ISessionService, SessionService>();

                // إدارة المستخدمين والأدوار والقوائم المرجعية — الفرض والتدقيق داخل الخدمة.
                services.AddSingleton<IUserAdminService, UserAdminService>();
                services.AddSingleton<IRoleAdminService, RoleAdminService>();
                services.AddSingleton<IReferenceDataService, ReferenceDataService>();
                services.AddSingleton<ISettingsService, SettingsService>();
                services.AddSingleton<IDemoDataService, DemoDataService>();
                services.AddSingleton<IAuditQueryService, AuditQueryService>();

                // عقود دورة الحوادث (المرحلة الثالثة): بلاغ ← حادث ← إغلاق + تقييم المخاطر.
                services.AddSingleton<IReportService, ReportService>();
                services.AddSingleton<IIncidentService, IncidentService>();
                services.AddSingleton<HttpClient>(sp => new HttpClient
                {
                    DefaultRequestHeaders = { { "User-Agent", "ECDMS-Desktop/1.0" } },
                    Timeout = TimeSpan.FromSeconds(10)
                });
                services.AddSingleton<IGeocodingService>(sp =>
                    new NominatimGeocodingService(sp.GetRequiredService<HttpClient>()));
                services.AddSingleton<IRiskAssessmentService, RiskAssessmentService>();

                // عقود العمليات (المرحلة الرابعة): فرق وموارد ومهام وأضرار وخدمات وتنسيق.
                services.AddSingleton<ITeamService, TeamService>();
                services.AddSingleton<IResourceService, ResourceService>();
                services.AddSingleton<ITaskService, TaskService>();
                services.AddSingleton<IDamageService, DamageService>();
                services.AddSingleton<IServiceDisruptionService, ServiceDisruptionService>();
                services.AddSingleton<ICoordinationService, CoordinationService>();

                // منصة المرحلة السادسة: إشعارات داخل التطبيق خلف قناة قابلة للتوسّع (D-09).
                services.AddSingleton<INotificationChannel, InAppNotificationChannel>();
                services.AddSingleton<INotificationService, NotificationService>();

                // لوحة القيادة: 12 مؤشراً حيّاً من قاعدة البيانات وقت الفتح (T-24).
                services.AddSingleton<IDashboardService, DashboardService>();

                // مركز التقارير (D-08): بناء حيّ + تصدير QuestPDF/ClosedXML من الكيان نفسه.
                services.AddSingleton<IReportGenerationService, ReportGenerationService>();

                // المرفقات (T-15): فحص Magic bytes وحجم من الإعدادات — جذر تخزين خارج
                // مجلد التنفيذ (بيانات مستخدم لا أصول تطبيق).
                services.AddSingleton<IAttachmentService>(sp => new ECDMS.Infrastructure.Attachments.AttachmentService(
                    sp.GetRequiredService<EcdmsDbContext>(),
                    sp.GetRequiredService<IPermissionService>(),
                    sp.GetRequiredService<IAuditWriter>(),
                    Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ECDMS",
                        "attachments")));
            })
            .Build();
    }

    /// <summary>
    /// تهيئة أولية للقاعدة عند الإقلاع: ترحيلات إن وُجدت، ثم بذر آمن (idempotent).
    /// الفشل هنا ليس قاتلاً: نُسجّل تحذيراً وتظهر شاشة الدخول حالتها صريحة
    /// (قاعدة غير مهيأة) بدل رسالة تقنية غامضة.
    /// </summary>
    private async Task InitializeDatabaseAsync(ILogger logger)
    {
        if (_host is null)
        {
            return;
        }

        var status = _host.Services.GetRequiredService<AppStatus>();

        try
        {
            // Database.Migrate() is synchronous, so run all database work away from
            // the dispatcher and keep the WPF window responsive during startup.
            var result = await Task.Run(async () =>
            {
                using var scope = _host.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<EcdmsDbContext>();
                var pendingMigrations = dbContext.Database.GetPendingMigrations().ToList();
                if (pendingMigrations.Count > 0)
                {
                    dbContext.Database.Migrate();
                }

                var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
                return await DbSeeder.ApplyAsync(
                    dbContext,
                    configuration["Bootstrap:AdminUsername"],
                    configuration["Bootstrap:AdminPassword"]);
            });

            status.DatabaseReady = true;
            status.ConnectionLabel = "قاعدة البيانات: متصلة (ترحيلات وبذر مطبّقان)";
            DatabaseInitializedLog(
                logger,
                result.PermissionsAdded,
                result.RolesAdded,
                result.BootstrapAdminCreated,
                null);
        }
        catch (Exception ex)
        {
            status.DatabaseReady = false;
            status.ConnectionLabel = "قاعدة البيانات: غير مهيّأة — راجع سجل الأخطاء";
            DatabaseInitFailedLog(logger, ex);
        }
    }
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // معالجة مركزية: نسجّل تقنياً ونعرض رسالة عربية بلا تفاصيل تقنية أو أسرار (متطلب 9).
        var logger = _host?.Services.GetService<ILoggerFactory>()?.CreateLogger<App>();
        if (logger is not null)
        {
            UnhandledUiExceptionLog(logger, e.Exception);
        }

        MessageBox.Show(
            "حدث خطأ غير متوقع أثناء تنفيذ العملية. تم تسجيل التفاصيل في سجل الأخطاء.",
            "خطأ",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
