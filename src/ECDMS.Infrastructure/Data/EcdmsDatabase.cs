using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ECDMS.Infrastructure.Data;

/// <summary>
/// نقطة توحيد إعداد اتصال قاعدة البيانات (قرار D-05: سلسلة الاتصال تأتي من
/// appsettings.Local.json خارج Git أو متغير البيئة ECDMS__ConnectionStrings__Main —
/// لا تُكتب قيمة حقيقية هنا أبداً).
/// </summary>
public static class EcdmsDatabase
{
    /// <summary>يضبط الخيارات بالنمط الموحد: Npgsql + تسمية snake_case.</summary>
    public static DbContextOptionsBuilder<EcdmsDbContext> Configure(
        DbContextOptionsBuilder<EcdmsDbContext> builder,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Apply(builder, connectionString);

        return builder;
    }

    /// <summary>
    /// نفس الإعداد لبناء غير مُعمَّم — كما يستدعيه <c>AddDbContext&lt;T&gt;</c> في جذر التكوين،
    /// حتى لا تتفرّع تسمية snake_case بين الترحيلات ووقت التشغيل فتختلّ المطابقة.
    /// </summary>
    public static void Configure(DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Apply(builder, connectionString);
    }

    private static void Apply(DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        builder
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();
    }

    public static DbContextOptions<EcdmsDbContext> CreateOptions(string connectionString)
        => Configure(new DbContextOptionsBuilder<EcdmsDbContext>(), connectionString).Options;

    /// <summary>فحص سريع لتوفر الخادم دون فتح اتصال دائم — لحالة شريط الواجهة.</summary>
    public static async Task<bool> CanConnectAsync(
        string connectionString,
        CancellationToken cancellationToken = default)
    {
        var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        await using (dataSource)
        {
            try
            {
                await dataSource.OpenConnectionAsync(cancellationToken);
                return true;
            }
            catch (NpgsqlException)
            {
                return false;
            }
        }
    }
}
