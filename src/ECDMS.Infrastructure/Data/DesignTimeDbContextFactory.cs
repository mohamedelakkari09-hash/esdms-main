using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// مصنع تصميم لأداة <c>dotnet ef</c> — لا يُستخدم وقت التشغيل.
/// تُمرر سلسلة الاتصال عبر ECDMS_DESIGN_CS؛ لا تُحفظ بيانات اتصال في المصدر.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<EcdmsDbContext>
{
    public EcdmsDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("ECDMS_DESIGN_CS")
            ?? throw new InvalidOperationException(
                "Set ECDMS_DESIGN_CS to a database connection string before running dotnet ef.");

        var options = EcdmsDatabase.CreateOptions(connectionString);
        return new EcdmsDbContext(options);
    }
}
