using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;

namespace ECDMS.Infrastructure.Logging;

/// <summary>
/// إعداد تسجيل الأخطاء المركزي (Serilog → ملفات متدورة يومياً).
/// سياسة السجل: لا تُسجَّل كلمات المرور ولا الرموز السرية ولا محتوى المرفقات (متطلب 11).
/// </summary>
public static class SerilogSetup
{
    /// <param name="services">حاوية حقن التبعيات.</param>
    /// <param name="logDirectory">مجلد ملفات السجل — يُنشأ إن لم يوجد؛ المسار خارج مجلد البيانات العام.</param>
    /// <param name="minimumLevel">أدنى مستوى يُسجَّل (افتراضي Information).</param>
    public static IServiceCollection AddEcdmsLogging(
        this IServiceCollection services,
        string logDirectory,
        LogEventLevel minimumLevel = LogEventLevel.Information)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);

        Directory.CreateDirectory(logDirectory);

        var logger = new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .Enrich.WithProperty("Application", "ECDMS")
            .WriteTo.File(
                path: Path.Combine(logDirectory, "ecdms-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 31,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(logger, dispose: true);
        });

        return services;
    }
}
