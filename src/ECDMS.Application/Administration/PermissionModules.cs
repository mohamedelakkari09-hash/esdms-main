namespace ECDMS.Application.Administration;

/// <summary>
/// وحدات الكتالوج بالعربية (‎module.action‎) — لعرض المصفوفة مجمّعة في الواجهة.
/// المصدر الوحيد للاسم العربي للوحدة؛ الوحدة غير المعروفة تُعرض بكودها بدل اختراع ترجمة.
/// </summary>
public static class PermissionModules
{
    /// <summary>خريطة بادئة الكود (وحدة) إلى اسم عربي — وفق docs/phase-0/08 قسم ب.</summary>
    private static readonly Dictionary<string, string> ArabicNames =
        new(StringComparer.Ordinal)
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

    /// <summary>بادئة الكود قبل النقطة الأولى — الوحدة؛ كود بلا نقطة يُعامَل كوحدة كاملة.</summary>
    public static string ModuleOf(string permissionCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);

        var dot = permissionCode.IndexOf('.', StringComparison.Ordinal);
        return dot <= 0 ? permissionCode : permissionCode[..dot];
    }

    /// <summary>الاسم العربي للوحدة، أو الوحدة نفسها إن لم تُسجَّل (بلا ترجمة مخترعة).</summary>
    public static string NameOf(string module) =>
        !string.IsNullOrWhiteSpace(module) && ArabicNames.TryGetValue(module, out var name)
            ? name
            : module;
}
