namespace ECDMS.Application.Identity;

/// <summary>رفض تنفيذ إجراء لانعدام الصلاحية — يُعرض كرسالة عربية بلا تفاصيل تقنية.</summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException(string permissionCode, string message)
        : base(message)
    {
        PermissionCode = permissionCode;
    }

    /// <summary>الصلاحية المطلوبة — تُسجَّل في audit_logs مع المحاولة.</summary>
    public string PermissionCode { get; }
}
