using ECDMS.Application.Navigation;
using FluentAssertions;
using Xunit;

namespace ECDMS.UnitTests.Navigation;

/// <summary>اكتمال وثبات المسارات الدائمة (21 شاشة — أضيف create-incident و resource-usage-history و resource-import).</summary>
public sealed class ScreenRoutesTests
{
    [Fact]
    public void All_contains_exactly_21_routes()
        => ScreenRoutes.All.Should().HaveCount(21);

    [Fact]
    public void Sidebar_contains_19_routes_without_login_or_detail()
    {
        ScreenRoutes.Sidebar.Should().HaveCount(19);
        ScreenRoutes.Sidebar.Should().NotContain(ScreenRoutes.Login);
        ScreenRoutes.Sidebar.Should().NotContain(ScreenRoutes.IncidentDetail);
    }

    [Fact]
    public void Sidebar_routes_are_all_registered_in_All()
        => ScreenRoutes.Sidebar.Should().BeSubsetOf(ScreenRoutes.All);

    [Fact]
    public void All_routes_are_unique()
    {
        ScreenRoutes.All.Should().OnlyHaveUniqueItems();
        ScreenRoutes.Sidebar.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void All_routes_are_clean_slugs()
        => ScreenRoutes.All.Should().OnlyContain(route =>
            !string.IsNullOrWhiteSpace(route)
            && route == route.Trim()
            && !route.Contains(' '));

    [Fact]
    public void All_routes_are_lowercase()
    {
        foreach (var route in ScreenRoutes.All)
        {
            route.Should().Be(route.ToLowerInvariant());
        }
    }

    [Fact]
    public void IncidentDetail_route_exists_for_deep_navigation()
        => ScreenRoutes.All.Should().Contain(ScreenRoutes.IncidentDetail);
}
