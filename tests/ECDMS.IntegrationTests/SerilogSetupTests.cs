using ECDMS.Infrastructure.Logging;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>تسجيل الأخطاء المركزي: ملف فعلي يُنشأ ويُغلق ويدوّن عند التخلص (متطلب 11).</summary>
public sealed class SerilogSetupTests
{
    [Fact]
    public void AddEcdmsLogging_writes_file_and_flushes_on_dispose()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ecdms-logtest-" + Guid.NewGuid().ToString("N"));

        try
        {
            var services = new ServiceCollection();
            services.AddEcdmsLogging(directory, LogEventLevel.Debug);

            using (var provider = services.BuildServiceProvider())
            {
                var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Integration");
                logger.LogInformation("ECDMS integration smoke {Code}", 42);
            }

            var files = Directory.GetFiles(directory, "ecdms-*.log");
            files.Should().NotBeEmpty("ملف السجل يجب أن يُنشأ بعد التهيئة");

            var content = File.ReadAllText(files[0]);
            content.Should().Contain("ECDMS integration smoke")
                .And.Contain("42")
                .And.Contain("[INF]");
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void AddEcdmsLogging_rejects_blank_directory()
    {
        var services = new ServiceCollection();

        var act = () => services.AddEcdmsLogging("   ");

        act.Should().Throw<ArgumentException>();
    }
}
