using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// توليد الأرقام المرجعية (RPT-/INC-YYYY-NNNN) داخل معاملة الإنشاء — docs/phase-0/04 و:
/// البادئة والسنة تحصلان على قفل مستشار (pg_advisory_xact_lock) حتى لا يتساوَ رقمان
/// عند معاملتين متزامنتين، والعدّ من الصفوف الموجودة (لا حذف فيزيالي للأرقام = لا فجوات).
/// يشترط معاملة EF مفتوحة يديرها كائن النداء.
/// </summary>
public static class ReferenceNumberGenerator
{
    /// <summary>
    /// يعيد الرقم التالي مثل <c>RPT-2026-0007</c>: يقفل (البادئة، السنة) ثم يعدّ
    /// ما يطابق البادئة عبر <paramref name="countByPrefixAsync"/> ويعيد العد + 1.
    /// </summary>
    public static async Task<string> NextAsync(
        EcdmsDbContext dbContext,
        string prefix,
        Func<string, Task<int>> countByPrefixAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentNullException.ThrowIfNull(countByPrefixAsync);

        var year = DateTimeOffset.UtcNow.Year;
        var likePrefix = $"{prefix}-{year}-";

        // قفل مستشار على مفتاح (البادئة، السنة) — حصر التزامن على البادئة نفسها.
        await dbContext.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtext({0}))",
            new object[] { $"{prefix}:{year}" });

        var count = await countByPrefixAsync(likePrefix);
        return $"{likePrefix}{count + 1:D4}";
    }
}
