namespace ECDMS.Application.Administration;

/// <summary>
/// عقد إعدادات التشغيل (<c>system_settings</c>): القراءة والتحرير خلف
/// <c>settings.manage</c> (docs/phase-0/08 — الإدارة). كل تعديل يُدوَّن في التدقيق
/// قبل/بعد، والقيمة تُتحقق كـJSON صالح حسب نوعها قبل القبول — الإعدادات الفعلية
/// التي تستهلكها الخدمات (حد المرفقات/عتبة التأخر) تُقرأ وقت الاستعمال لا وقت التعديل.
/// </summary>
public interface ISettingsService
{
    /// <summary>كل الإعدادات للأعرض — القيم الحساسة تعود مموّهة لا نصّها.</summary>
    Task<IReadOnlyList<SettingView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default);

    /// <summary>تعديل قيمة إعداد واحد (خلف settings.manage) بقيد تدقيق قبل/بعد.</summary>
    Task<SettingView> UpdateAsync(
        Guid actorUserId,
        string key,
        string valueJson,
        CancellationToken cancellationToken = default);
}

/// <summary>صورة إعداد للعرض — المفتاح والقيمة والحساسية والوصف ومن عدّلها أخيراً.</summary>
public sealed record SettingView(
    string Key,
    string ValueJson,
    bool IsSensitive,
    string? DescriptionAr,
    Guid? UpdatedBy,
    string? UpdatedByUsername,
    DateTimeOffset UpdatedAt);
