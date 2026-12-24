using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace ECDMS.UnitTests.Navigation;

/// <summary>اختبارات خدمة التنقل — منطق صافٍ بلا WPF (ADR-002).</summary>
public sealed class NavigationServiceTests
{
    private static NavigationService CreateService() => new(NullLogger<NavigationService>.Instance);

    private sealed class StubScreen(string route) : IScreenViewModel
    {
        public string Route { get; } = route;

        public string Title => $"عنوان {Route}";
    }

    [Fact]
    public void Register_then_navigate_returns_screen_and_updates_state()
    {
        var service = CreateService();
        service.Register("home", _ => new StubScreen("home"));

        service.Navigate("home");

        service.CurrentRoute.Should().Be("home");
        service.Current.Should().BeOfType<StubScreen>();
        service.Current!.Route.Should().Be("home");
    }

    [Fact]
    public void Navigate_raises_Navigated_with_previous_route()
    {
        var service = CreateService();
        service.Register("a", _ => new StubScreen("a"));
        service.Register("b", _ => new StubScreen("b"));

        NavigationEventArgs? captured = null;
        service.Navigated += (_, e) => captured = e;

        service.Navigate("a");
        service.Navigate("b");

        captured.Should().NotBeNull();
        captured!.Route.Should().Be("b");
        captured.PreviousRoute.Should().Be("a");
        captured.Screen.Route.Should().Be("b");
    }

    [Fact]
    public void Navigate_to_unregistered_route_throws_RouteNotFoundException()
    {
        var service = CreateService();

        var act = () => service.Navigate("missing");

        act.Should().Throw<RouteNotFoundException>()
            .Which.Route.Should().Be("missing");
    }

    [Fact]
    public void Registering_same_route_twice_throws()
    {
        var service = CreateService();
        service.Register("x", _ => new StubScreen("x"));

        var act = () => service.Register("x", _ => new StubScreen("x"));

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Factory_returning_null_throws_InvalidOperation()
    {
        var service = CreateService();
        service.Register("null", _ => null!);

        var act = () => service.Navigate("null");

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void IsRegistered_reflects_registration_state()
    {
        var service = CreateService();

        service.IsRegistered("z").Should().BeFalse();
        service.Register("z", _ => new StubScreen("z"));
        service.IsRegistered("z").Should().BeTrue();
    }

    [Fact]
    public void Navigate_passes_null_parameter_by_default()
    {
        var service = CreateService();
        object? seen = "unset";
        service.Register("p", parameter =>
        {
            seen = parameter;
            return new StubScreen("p");
        });

        service.Navigate("p");

        seen.Should().BeNull();
    }
}
