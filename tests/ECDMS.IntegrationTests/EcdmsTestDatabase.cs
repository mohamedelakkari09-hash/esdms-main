using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// قاعدة اختبار حقيقية (PostgreSQL) لاختبارات طبقة البيانات والمصادقة:
/// - وصلة الاتصال من متغير البيئة <c>ECDMS_TEST_CS</c>؛ غيابه = تخطٍّ معلن عند الاكتشاف
///   (انظر <see cref="DatabaseFactAttribute"/>) لا فشل ولا نجاح وهمي.
/// - حماية: يُرفض العمل إن لم يحمل اسم قاعدة البيانات كلمة <c>test</c>، حماية لأي بيانات حقيقية.
/// - التهيئة: حذف وإعادة إنشاء المخطط **بالترحيلات** ثم البذر — أي أن الاختبارات تمشي على مسار
///   الإنتاج نفسه (`Migrate`) لا على مسار `EnsureCreated`.
/// - التنظيف: تُحذف قاعدة الاختبار عند انتهاء الصف.
/// </summary>
public sealed class EcdmsTestDatabase : IAsyncLifetime
{
    /// <summary>اسم متغير البيئة الذي يحمل وصلة قاعدة الاختبار.</summary>
    public const string ConnectionStringVariable = "ECDMS_TEST_CS";

    public EcdmsDbContext DbContext { get; private set; } = null!;

    /// <summary>وصلة قاعدة الاختبار — لبناء سياق منفصل في اختبارات تعمد إفساد حالة التتبع.</summary>
    public string ConnectionString { get; private set; } = string.Empty;

    public DbSeeder.SeedResult SeedResult { get; private set; } = null!;

    /// <summary>
    /// سبب تخطّي الاختبارات أو <c>null</c> إن كانت البيئة مهيّأة.
    /// يُستخدم عند الاكتشاف (سمة الاختبار) وعند التهيئة معاً.
    /// </summary>
    public static string? SkipReason()
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return $"اختبارات قاعدة البيانات تحتاج متغير البيئة {ConnectionStringVariable} "
                + "(مثال: Host=127.0.0.1;Port=5432;Database=ecdms_test;Username=ecdms).";
        }

        var databaseName = new NpgsqlConnectionStringBuilder(connectionString).Database ?? string.Empty;
        if (!databaseName.Contains("test", StringComparison.OrdinalIgnoreCase))
        {
            return $"اسم قاعدة البيانات «{databaseName}» لا يحمل كلمة test — "
                + "يرفض الاختبار العمل على قاعدة قد تحمل بيانات حقيقية.";
        }

        return null;
    }

    public async Task InitializeAsync()
    {
        var skipReason = SkipReason();
        if (skipReason is not null)
        {
            throw new InvalidOperationException(skipReason);
        }

        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)!;

        ConnectionString = connectionString;
        DbContext = new EcdmsDbContext(EcdmsDatabase.CreateOptions(connectionString));

        await DbContext.Database.EnsureDeletedAsync();
        await DbContext.Database.MigrateAsync();

        SeedResult = await DbSeeder.ApplyAsync(DbContext, "it.bootstrap", "It#Bootstrap!2026");
    }

    public async Task DisposeAsync()
    {
        if (DbContext is null)
        {
            return;
        }

        await DbContext.Database.EnsureDeletedAsync();
        await DbContext.DisposeAsync();
    }
}

/// <summary>
/// مجموعة اختبارات قاعدة البيانات: كل الصفوف تشترك في Fixture واحد وتُنفَّذ تسلسلياً
/// (‏xUnit تُشغّل المجموعات متوازية)، فلا تحذف صفٌّ قاعدة الاختبار أثناء عمل صفٍّ آخر.
/// </summary>
[CollectionDefinition(Name)]
public sealed class EcdmsDatabaseTestsGroup : ICollectionFixture<EcdmsTestDatabase>
{
    public const string Name = "EcdmsDatabase";
}

/// <summary>
/// سمة اختبار لقاعدة البيانات: تُعلن التخطي عند الاكتشاف ما لم تكن
/// <c>ECDMS_TEST_CS</c> مضبوطة على قاعدة اختبار حقيقية — فيبقى `dotnet test` نظيفاً
/// بلا قاعدة، ولا يتحوّل التخطي إلى نجاح وهمي.
/// </summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public override string? Skip
    {
        get => EcdmsTestDatabase.SkipReason() ?? base.Skip;
        set => base.Skip = value;
    }
}
