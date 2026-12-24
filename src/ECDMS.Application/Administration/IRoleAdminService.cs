namespace ECDMS.Application.Administration;

/// <summary>
/// عقد تحرير مصفوفة الأدوار × الصلاحيات (وثائق phase-0/08 أقسام د، هـ — صلاحية <c>role.manage</c>):
/// قراءة الكتالوج (55 صلاحية مجمّعة بوحداتها العربية) ومنح كل دور من القاعدة، واستبدال منح دور
/// واحد بمعاملة واحدة — بقيد تدقيق واحد <c>role.permissions_changed</c> يحمل قوائم قبل/بعد
/// والسبب (تغيير بلا فرق = بلا قيد). حمايتان مقصودتان في الخدمة لا في الواجهة:
/// الصلاحيات الإدارية لا تُمنح لدور خارج sys_admin/ops_manager، ولا يُسحب role.manage عن كل
/// الأدوار دفعة واحدة (حماية إقفال ذاتي). كل استدعاء يبدأ بفرض role.manage باسم المنفّذ.
/// </summary>
public interface IRoleAdminService
{
    /// <summary>الكتالوج كاملاً وصفوف الأدوار بمنحها الحالية — قراءة خلف role.manage.</summary>
    Task<RoleMatrix> GetMatrixAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// يستبدل منح دور واحد بالقائمة المطلوبة في معاملة واحدة: الفروقات فقط تُطبَّق وتُدوَّن،
    /// وإعادة الحفظ المطابق لا تُنتج قيداً. رمز الدور غير المعروف أو صلاحية خارج الكتالوج
    /// يُرفضان برسالة عربية.
    /// </summary>
    Task<RoleGrants> SetRolePermissionsAsync(
        Guid actorUserId,
        string roleCode,
        IReadOnlyCollection<string> grantedPermissionCodes,
        string? reason,
        CancellationToken cancellationToken = default);
}

/// <summary>مصفوفة كاملة لشاشة التحرير: الكتالوج مع الوحدات العربية، وصفوف الأدوار بمنحها.</summary>
public sealed record RoleMatrix(
    IReadOnlyList<PermissionOption> Permissions,
    IReadOnlyList<RoleGrants> Roles);

/// <summary>صلاحية واحدة من الكتالوج — كودها واسمها العربي واسم وحدتها العربية للتصنيف في العرض.</summary>
public sealed record PermissionOption(string Code, string NameAr, string Module);

/// <summary>صف دور في المصفوفة: بياناته وأكواد الصلاحيات الممنوحة له الآن.</summary>
public sealed record RoleGrants(
    string Code,
    string NameAr,
    bool IsSystem,
    IReadOnlyList<string> PermissionCodes);
