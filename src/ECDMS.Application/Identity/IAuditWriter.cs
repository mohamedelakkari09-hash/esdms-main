namespace ECDMS.Application.Identity;

/// <summary>قلم التدقيق — كل إجراء حساس أو رفض يمرّ من هنا إلى audit_logs (append-only).</summary>
public interface IAuditWriter
{
    Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}

/// <summary>
/// حدث تدقيق واحد — الحقول قبل/بعد بصيغة JSON نصي؛ القيم الحساسة (كلمات المرور)
/// ممنوعة فيها صراحةً (متطلب 11).
/// </summary>
public sealed record AuditEntry(
    string Action,
    Guid? UserId,
    string? Username,
    string? EntityType,
    string? EntityId,
    string? BeforeJson,
    string? AfterJson,
    string? Reason);
