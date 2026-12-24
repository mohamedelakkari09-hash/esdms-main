using System.Reflection;
using FluentAssertions;
using Xunit;

namespace ECDMS.ArchitectureTests;

/// <summary>
/// قواعد المعمارية آلياً بمرآة التحميل — وفق docs/phase-0/05-solution-structure.md.
/// ECDMS.Desktop غير مرجَّع عمداً (net10.0-windows لا يُستدعى من net10.0؛ قواعده مصدرية).
/// </summary>
public sealed class LayerDependencyTests
{
    private static readonly string[] WpfAssemblies =
    [
        "WindowsBase",
        "PresentationFramework",
        "PresentationCore",
        "System.Xaml",
        "Microsoft.WindowsDesktop.App",
    ];

    private static readonly Dictionary<string, string[]> AllowedEcdmsDependencies = new(StringComparer.Ordinal)
    {
        ["ECDMS.Domain"] = [],
        ["ECDMS.Contracts"] = [],
        ["ECDMS.Application"] = ["ECDMS.Domain", "ECDMS.Contracts"],
        ["ECDMS.Infrastructure"] = ["ECDMS.Domain", "ECDMS.Contracts", "ECDMS.Application"],
        ["ECDMS.Reporting"] = ["ECDMS.Domain", "ECDMS.Contracts", "ECDMS.Application"],
        ["ECDMS.Integrations"] = ["ECDMS.Domain", "ECDMS.Contracts", "ECDMS.Application"],
    };

    [Theory]
    [InlineData("ECDMS.Domain")]
    [InlineData("ECDMS.Contracts")]
    [InlineData("ECDMS.Application")]
    [InlineData("ECDMS.Infrastructure")]
    [InlineData("ECDMS.Reporting")]
    [InlineData("ECDMS.Integrations")]
    public void Layer_references_stay_within_allowed_boundaries(string layer)
    {
        var assembly = Assembly.Load(layer);

        var ecdmsReferences = assembly.GetReferencedAssemblies()
            .Where(reference => reference.Name is not null
                && reference.Name.StartsWith("ECDMS", StringComparison.Ordinal))
            .Select(reference => reference.Name!)
            .ToList();

        ecdmsReferences.Should().BeSubsetOf(
            AllowedEcdmsDependencies[layer],
            $"مشروع {layer} لا يجوز أن يعتمد على طبقات خارج مخطط المعمارية");
    }

    [Theory]
    [InlineData("ECDMS.Domain")]
    [InlineData("ECDMS.Contracts")]
    [InlineData("ECDMS.Application")]
    [InlineData("ECDMS.Infrastructure")]
    [InlineData("ECDMS.Reporting")]
    [InlineData("ECDMS.Integrations")]
    public void No_layer_may_reference_WPF(string layer)
    {
        var assembly = Assembly.Load(layer);

        var referencedNames = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToList();

        referencedNames.Should().NotContain(
            name => WpfAssemblies.Contains(name, StringComparer.Ordinal),
            $"WPF مقصور على مشروع ECDMS.Desktop وحده (ADR-001)");
    }

    [Fact]
    public void Domain_and_Contracts_are_dependency_free_layers()
    {
        foreach (var layer in new[] { "ECDMS.Domain", "ECDMS.Contracts" })
        {
            var ecdmsReferences = Assembly.Load(layer).GetReferencedAssemblies()
                .Where(reference => reference.Name is not null
                    && reference.Name.StartsWith("ECDMS", StringComparison.Ordinal));

            ecdmsReferences.Should().BeEmpty($"{layer} طبقة أساسية لا ت depend على غيرها");
        }
    }
}
