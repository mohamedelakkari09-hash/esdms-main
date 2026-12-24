namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// كتالوج الصلاحيات الـ55 — كود <c>module.action</c> واسم عربي، حرفياً من
/// docs/phase-0/08 قسم ب. جدول ثابت: لا يُحذف ولا يتغير كوده بعد التهيئة.
/// </summary>
internal static class PermissionCatalog
{
    /// <summary>(الكود، الاسم العربي) بترتيب الوحدات كما في الوثيقة.</summary>
    public static readonly (string Code, string NameAr)[] All =
    [
        // البلاغات
        ("report.create", "إنشاء بلاغ"),
        ("report.edit", "تعديل بلاغ"),
        ("report.review", "مراجعة بلاغ"),
        ("report.verify", "التحقق من بلاغ"),
        ("report.convert", "تحويل بلاغ إلى حادث"),
        ("report.view_all", "عرض جميع البلاغات"),
        // الحوادث
        ("incident.create", "إنشاء حادث"),
        ("incident.edit", "تعديل بيانات حادث"),
        ("incident.view", "عرض الحوادث"),
        ("incident.transition", "تغيير حالة الحادث"),
        ("incident.change_severity", "تغيير خطورة الحادث"),
        ("incident.assign", "إسناد مسؤول الحادث"),
        ("incident.close", "إغلاق حادث"),
        ("incident.close_override", "إغلاق استثنائي (تجاوز المسار)"),
        ("incident.reopen", "إعادة فتح حادث"),
        // تقييم المخاطر
        ("risk.assess", "إجراء تقييم مخاطر"),
        ("risk.approve", "اعتماد تقييم المخاطر"),
        ("risk.override", "تجاوز نتيجة تقييم آلية"),
        // الأضرار
        ("damage.record", "تسجيل ضرر"),
        ("damage.edit", "تعديل ضرر"),
        ("damage.approve_cost", "اعتماد التكلفة التقديرية"),
        // الفرق
        ("team.view", "عرض الفرق"),
        ("team.manage", "إدارة الفرق"),
        ("team.update_availability", "تحديث إتاحة فريق"),
        // الموارد
        ("resource.view", "عرض الموارد"),
        ("resource.manage", "إدارة المخزون"),
        ("resource.allocate", "تخصيص مورد"),
        ("resource.release", "استرجاع مورد"),
        // المهام
        ("task.create", "إنشاء مهمة"),
        ("task.assign", "إسناد مهمة"),
        ("task.update_status", "تحديث حالة مهمة"),
        ("task.report_completion", "تقرير إنجاز مهمة"),
        ("task.approve", "اعتماد إنجاز مهمة"),
        // الخدمات البلدية
        ("service.view", "عرض الخدمات البلدية"),
        ("service.manage", "إدارة الخدمات البلدية"),
        ("service.restore", "استعادة خدمة"),
        // التنسيق مع الجهات
        ("liaison.view", "عرض دليل الجهات"),
        ("liaison.create_request", "طلب دعم من جهة"),
        ("liaison.record_response", "تسجيل رد جهة"),
        // الخريطة
        ("map.view", "عرض الخريطة"),
        ("map.measure", "قياس المسافات"),
        // التقارير
        ("report_gen.view", "عرض التقارير"),
        ("report_gen.export", "تصدير التقارير"),
        // الإشعارات
        ("notif.view", "عرض الإشعارات"),
        ("notif.send_internal", "إرسال إشعار داخلي"),
        ("notif.manage_channels", "إدارة قنوات الإشعارات"),
        // التدقيق
        ("audit.view", "عرض سجل التدقيق"),
        ("audit.export", "تصدير سجل التدقيق"),
        // الإدارة
        ("user.manage", "إدارة المستخدمين"),
        ("role.manage", "إدارة الأدوار والصلاحيات"),
        ("settings.manage", "إدارة إعدادات النظام"),
        ("refdata.manage", "إدارة البيانات المرجعية"),
        ("demo.seed", "تهيئة بيانات تجريبية"),
        // المرفقات
        ("attachment.upload", "رفع مرفق"),
        ("attachment.delete", "حذف مرفق"),
    ];

    /// <summary>اسم الوحدة العربية حسب البادئة قبل النقطة — لتصنيف العرض في المصفوفة.</summary>
    private static readonly Dictionary<string, string> ModuleArByPrefix = new(StringComparer.Ordinal)
    {
        ["report"] = "البلاغات",
        ["incident"] = "الحوادث",
        ["risk"] = "تقييم المخاطر",
        ["damage"] = "الأضرار",
        ["team"] = "الفرق",
        ["resource"] = "الموارد",
        ["task"] = "المهام",
        ["service"] = "الخدمات البلدية",
        ["liaison"] = "التنسيق مع الجهات",
        ["map"] = "الخريطة",
        ["report_gen"] = "التقارير",
        ["notif"] = "الإشعارات",
        ["audit"] = "التدقيق",
        ["user"] = "الإدارة",
        ["role"] = "الإدارة",
        ["settings"] = "الإدارة",
        ["refdata"] = "الإدارة",
        ["demo"] = "الإدارة",
        ["attachment"] = "المرفقات",
    };

    /// <summary>اسم وحدة الصلاحية بالعربية (بادئتها قبل النقطة) — معروفة أو البادئة نفسها.</summary>
    public static string ModuleAr(string code)
    {
        var prefix = code.Split('.')[0];
        return ModuleArByPrefix.TryGetValue(prefix, out var moduleAr) ? moduleAr : prefix;
    }
}
