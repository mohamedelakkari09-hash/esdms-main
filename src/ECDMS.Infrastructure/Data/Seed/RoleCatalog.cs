namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>الأدوار العشرة الأولية — docs/phase-0/08 قسم أ (قرار D-01 للمراجعة).</summary>
internal static class RoleCatalog
{
    /// <summary>(الكود، الاسم العربي) — الأعشرة أدوار، كلها أدوار نظام لا تُحذف.</summary>
    public static readonly (string Code, string NameAr)[] All =
    [
        ("sys_admin", "مسؤول النظام"),
        ("ops_manager", "مدير مركز العمليات"),
        ("reports_officer", "مسؤول البلاغات"),
        ("field_verifier", "محقق/معاين ميداني"),
        ("team_lead", "قائد فريق"),
        ("resources_officer", "مسؤول الموارد"),
        ("services_officer", "مسؤول الخدمات البلدية"),
        ("liaison_officer", "منسق الجهات"),
        ("auditor", "مدقق داخلي"),
        ("viewer", "مطلّع"),
    ];
}
