namespace ECDMS.Application.Administration;

/// <summary>
/// عقد إدارة القوائم المرجعية (وثائق phase-0/07 جدول <c>reference_data</c> — صلاحية <c>refdata.manage</c>):
/// قوائم قابلة للتحرير بفهرس نوع+كود، مع تفعيل/تعطيل، والحذف الجسدي مقتصراً على
/// <c>sys_admin</c> بسجل تدقيق (بند أ5 من الوثيقة).
/// </summary>
public interface IReferenceDataService
{
    /// <summary>أنواع القوائم الموجودة — لشريط التصفية.</summary>
    Task<IReadOnlyList<string>> GetTypesAsync(Guid actorId, CancellationToken cancellationToken = default);

    /// <summary>بنود نوع معيّن (أو كل الأنواع إن كان <c>null</c>) — مرتبة بالترتيب ثم الكود.</summary>
    Task<IReadOnlyList<ReferenceItem>> GetItemsAsync(Guid actorId, string? rtype, CancellationToken cancellationToken = default);

    /// <summary>يضيف بنداً جديداً برمز فريد داخل نوعه.</summary>
    Task<ReferenceItem> AddItemAsync(Guid actorId, AddReferenceItemRequest request, CancellationToken cancellationToken = default);

    /// <summary>ينقّح بنداً: الاسم العربي/الإنجليزي والترتيب والحالة.</summary>
    Task<ReferenceItem> UpdateItemAsync(
        Guid actorId,
        Guid itemId,
        string nameAr,
        string? nameEn,
        int sort,
        bool isActive,
        CancellationToken cancellationToken = default);

    /// <summary>حذف جسدي لبند مرجعي — يُرفض لغير <c>sys_admin</c> (بند أ5) ويُدوَّن في التدقيق.</summary>
    Task DeleteItemAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken = default);
}

/// <summary>بند مرجعي للعرض والتحرير.</summary>
public sealed record ReferenceItem(
    Guid Id,
    string Rtype,
    string Code,
    string NameAr,
    string? NameEn,
    bool IsActive,
    int Sort);

/// <summary>طلب إضافة بند — الرمز يُفحص ضمن نوعه لا عالمياً.</summary>
public sealed record AddReferenceItemRequest(
    string Rtype,
    string Code,
    string NameAr,
    string? NameEn,
    int Sort);
