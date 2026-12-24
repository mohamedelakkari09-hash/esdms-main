namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// كتالوج إعدادات التشغيل الافتراضية (system_settings) — يُبذر إضافة الناقص فقط
/// وقت التشغيل لا عبر HasData، فيبقى للمشغّل حق تعديل أي قيمة على شاشة الإعدادات
/// بقيد تدقيق. كل قيمة JSON صالحة حسب نوعها (رقم/نص/قائمة) والوصف عربي للعرض.
/// </summary>
public static class SettingCatalog
{
    /// <summary>
    /// (المفتاح، القيمة الافتراضية JSON، حساس، الوصف العربي).
    /// المفاتيح أسماء <c>domain.key</c> ثابتة تُستعمل في الكود ولا تُغيَّر بعد النشر.
    /// </summary>
    public static readonly (string Key, string ValueJson, bool IsSensitive, string DescriptionAr)[] All =
    [
        ("alerts.overdue_hours", "24", false,
            "عدد الساعات بعد استحقاق المهمة لتوليد تنبيه تأخر في صندوق الإشعارات."),
        ("attachments.max_mb", "10", false,
            "أقصى حجم مسموح للمرفق الواحد بالميجابايت — ما يتجاوزه يُرفض (T-15)."),
        ("attachments.allowed_mime",
            "[\"application/pdf\",\"image/jpeg\",\"image/png\",\"image/webp\",\"application/vnd.openxmlformats-officedocument.wordprocessingml.document\",\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet\",\"text/plain\"]",
            false,
            "أنواع الملفات المسموح رفعها — يُفحص محتوى الملف (Magic bytes) لا امتداده وحده (T-15)."),
        ("notifications.channel", "\"inapp\"", false,
            "قناة الإشعارات الفعالة — V1 داخل التطبيق فقط (D-09)، والتوسّع لاحقاً خلف INotificationChannel."),
        ("session.idle_minutes", "30", false,
            "مهلة خمول الجلسة قبل طلب إعادة الدخول (قرار D-12)."),
        ("session.sensitive_minutes", "5", false,
            "مهلة إعادة المصادقة للإجراءات الحساسة (قرار D-12)."),
        ("reference.format", "\"YYYY-NNNN\"", false,
            "صيغة الأرقام المرجعية RPT/INC/TSK/DMG/EXT (قرار D-11)."),
        ("ui.direction", "\"rtl\"", false,
            "اتجاه الواجهة — عربي RTL فقط في V1 مع بنية نصوص جاهزة للترجمة."),
    ];
}
