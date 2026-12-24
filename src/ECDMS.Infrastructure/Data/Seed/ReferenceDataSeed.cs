namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// بيانات مرجعية أولية — تُدرج عند أول تشغيل فقط (لا تتعارض مع تحرير المشغّل لاحقاً):
/// مصادر البيانات ومستويات التحقق من docs/phase-0/07، وقنوات البلاغ وتصنيفات الأزمات
/// كقوائم أولية قابلة للتحرير من شاشة البيانات المرجعية.
/// </summary>
internal static class ReferenceDataSeed
{
    /// <summary>(النوع، الكود، الاسم العربي).</summary>
    public static readonly (string Rtype, string Code, string NameAr)[] All =
    [
        // source_kind — حرفياً من الوثيقة
        ("source_kind", "EmployeeInput", "إدخال موظف"),
        ("source_kind", "Report", "بلاغ"),
        ("source_kind", "Citizen", "مواطن"),
        ("source_kind", "External", "جهة خارجية"),
        ("source_kind", "FileImport", "استيراد ملف"),
        ("source_kind", "FieldAssessment", "معاينة ميدانية"),
        ("source_kind", "Official", "مصدر رسمي"),
        ("source_kind", "Imported", "مستورد"),

        // verification_level — حرفياً من الوثيقة
        ("verification_level", "Unverified", "غير متحقق منه"),
        ("verification_level", "Verified", "متحقق منه"),
        ("verification_level", "Official", "رسمي"),

        // report_channel — قائمة أولية (قناة الاستقبال)
        ("report_channel", "Phone", "هاتف"),
        ("report_channel", "Hotline", "خط ساخن"),
        ("report_channel", "MobileApp", "تطبيق جوال"),
        ("report_channel", "Email", "بريد إلكتروني"),
        ("report_channel", "Field", "إبلاغ ميداني"),
        ("report_channel", "External", "جهة خارجية"),

        // incident_category — تصنيفات الأزمات (incident_types.category)
        ("incident_category", "Natural", "طبيعي"),
        ("incident_category", "Environmental", "بيئي"),
        ("incident_category", "Infrastructure", "بنية تحتية"),
        ("incident_category", "Multi", "متعدد"),
    ];
}
