namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// مصفوفة الأدوار × الصلاحيات — docs/phase-0/08 قسم ج، منقولة حرفياً (✔ وبُمنح «ب» تمنح الصلاحية؛
/// شرط الموافقة يُفَّض لاحقاً في طبقة الخدمة مع سبب إلزامي كما تنص الوثيقة).
/// </summary>
internal static class RolePermissionMatrix
{
    private const string Sa = "sys_admin";
    private const string Om = "ops_manager";
    private const string Ro = "reports_officer";
    private const string Fv = "field_verifier";
    private const string Tl = "team_lead";
    private const string Rs = "resources_officer";
    private const string Sv = "services_officer";
    private const string Lo = "liaison_officer";
    private const string Au = "auditor";
    private const string Vw = "viewer";

    /// <summary>الصحّ (غير الموثّق في أي صف من المصفوفة) — موثقة كافتراضات بانتظار D-01.</summary>
    public static readonly string[] AssumptionCodes =
    [
        "report.view_all",
        "team.update_availability",
        "resource.view",
        "service.view",
        "liaison.view",
        "notif.view",
        "notif.manage_channels",
    ];

    /// <summary>(كود الصلاحية، الأدوار الممنوحة) — 55 صلاحية تغطي المصفوفة كاملة.</summary>
    public static readonly (string Permission, string[] Roles)[] Grants =
    [
        // — صفوف المصفوفة (قسم ج) —
        ("report.create", [Sa, Om, Ro, Fv]),
        ("report.edit", [Sa, Om, Ro, Fv]),
        ("report.review", [Sa, Om, Ro, Fv]),
        ("report.verify", [Sa, Om, Ro]),
        ("report.convert", [Sa, Om, Ro]),
        ("incident.create", [Sa, Om, Ro, Fv]),
        ("incident.edit", [Sa, Om, Ro, Fv]),
        ("incident.view", [Sa, Om, Ro, Au]),
        ("incident.transition", [Sa, Om, Ro, Fv, Tl]),
        ("incident.change_severity", [Sa, Om, Ro, Fv]),
        ("incident.assign", [Sa, Om, Ro]),
        ("incident.close", [Sa, Om, Ro]),
        ("incident.close_override", [Sa, Om]),
        ("incident.reopen", [Sa, Om]),
        ("risk.assess", [Sa, Om, Ro, Fv, Tl]),
        ("risk.approve", [Sa, Om]),
        ("risk.override", [Sa, Om]),
        ("damage.record", [Sa, Om, Ro, Fv, Tl, Rs, Sv]),
        ("damage.edit", [Sa, Om, Ro, Fv, Tl, Rs, Sv]),
        ("damage.approve_cost", [Sa, Om, Sv]),
        ("team.view", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("team.manage", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("resource.manage", [Sa, Om, Rs, Au]),
        ("resource.allocate", [Sa, Om, Tl, Rs]),
        ("resource.release", [Sa, Om, Tl, Rs]),
        ("task.create", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo]),
        ("task.assign", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo]),
        ("task.update_status", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo]),
        ("task.report_completion", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo]),
        ("task.approve", [Sa, Om, Tl, Sv]),
        ("service.manage", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Au]),
        ("service.restore", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Au]),
        ("liaison.create_request", [Sa, Om, Ro, Lo, Au]),
        ("liaison.record_response", [Sa, Om, Ro, Lo, Au]),
        ("map.view", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("map.measure", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("report_gen.view", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("report_gen.export", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("notif.send_internal", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo]),
        ("audit.view", [Sa, Au]),
        ("audit.export", [Sa, Au]),
        ("user.manage", [Sa]),
        ("role.manage", [Sa]),
        ("settings.manage", [Sa, Om]),
        ("refdata.manage", [Sa, Om]),
        ("demo.seed", [Sa, Om]), // وثيقة 08: الصلاحيات الإدارية مقصورة على sys_admin و ops_manager
        ("attachment.upload", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo]),
        ("attachment.delete", [Sa, Ro]),

        // — صحّ غير مذكورة في المصفوفة — افتراضات موثقة (تُراجع عند اعتماد D-01) —
        ("report.view_all", [Sa, Om, Ro, Au]),
        ("liaison.view", [Sa, Om, Ro, Lo, Au]),
        ("team.update_availability", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("resource.view", [Sa, Om, Rs, Au]),
        ("service.view", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Au]),
        ("notif.view", [Sa, Om, Ro, Fv, Tl, Rs, Sv, Lo, Au, Vw]),
        ("notif.manage_channels", [Sa, Om]),
    ];
}
