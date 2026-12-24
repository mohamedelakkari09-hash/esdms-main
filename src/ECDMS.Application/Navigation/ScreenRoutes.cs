namespace ECDMS.Application.Navigation;

/// <summary>
/// المسارات الدائمة لشاشات النظام — القائمة الكاملة وفق docs/phase-0/06-ui-design.md (18 شاشة).
/// القيم نصوص ثابتة تُسجَّل وقت الإقلاع؛ غياب أي مسار عن التسجيل خطأ يُكتشف باختبار آلي.
/// </summary>
public static class ScreenRoutes
{
    public const string Login = "login";
    public const string Dashboard = "dashboard";
    public const string ReportsCenter = "reports-center";
    public const string Incidents = "incidents";
    public const string IncidentDetail = "incident-detail";
    public const string CreateIncident = "create-incident";
    public const string Map = "map";
    public const string Risk = "risk";
    public const string Damages = "damages";
    public const string Teams = "teams";
    public const string Tasks = "tasks";
    public const string Services = "services";
    public const string Coordination = "coordination";
    public const string Reports = "reports";
    public const string Notifications = "notifications";
    public const string UsersRoles = "users-roles";
    public const string Settings = "settings";
    public const string Audit = "audit";
    public const string ReferenceData = "reference-data";
    public const string ResourceUsageHistory = "resource-usage-history";
    public const string ResourceImport = "resource-import";

    /// <summary>كل المسارات (20) — تُستعمل في اختبار اكتمال التسجيل.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Login, Dashboard, ReportsCenter, Incidents, CreateIncident, IncidentDetail, Map, Risk, Damages,
        Teams, Tasks, Services, Coordination, Reports, Notifications, UsersRoles,
        Settings, Audit, ReferenceData, ResourceUsageHistory, ResourceImport,
    ];

    /// <summary>مسارات القائمة الجانبية (تستثني الدخول وتفاصيل الحادث الفرعية).</summary>
    public static IReadOnlyList<string> Sidebar { get; } =
    [
        Dashboard, ReportsCenter, Incidents, CreateIncident, Map, Risk, Damages, Teams, Tasks,
        Services, Coordination, Reports, Notifications, UsersRoles, Settings, Audit, ReferenceData,
        ResourceUsageHistory, ResourceImport,
    ];
}
