using ECDMS.Application.Screens;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECDMS.Application.Navigation;

/// <summary>
/// تنفيذ خدمة التنقل: تسجيل المسارات مرة عند الإقلاع وإنشاء الشاشة عند كل تنقّل.
/// بلا أي اعتمادية على WPF — تُختبر في ECDMS.UnitTests (ADR-002).
/// </summary>
public sealed class NavigationService : INavigationService
{
    // نمط LoggerMessage المُصرَّف بدل استدعاءات الامتدادات (CA1848/CA1873).
    private static readonly Action<ILogger, string?, string?, Exception?> NavigatedLog =
        LoggerMessage.Define<string?, string?>(
            LogLevel.Information,
            new EventId(1000, "Navigated"),
            "Navigated: {PreviousRoute} -> {Route}");

    private readonly Dictionary<string, Func<object?, IScreenViewModel>> _factories = new(StringComparer.Ordinal);
    private readonly ILogger<NavigationService> _logger;

    public NavigationService(ILogger<NavigationService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public IScreenViewModel? Current { get; private set; }

    public string? CurrentRoute { get; private set; }

    public event EventHandler<NavigationEventArgs>? Navigated;

    public void Register(string route, Func<object?, IScreenViewModel> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        ArgumentNullException.ThrowIfNull(factory);

        if (!_factories.TryAdd(route, factory))
        {
            throw new InvalidOperationException($"Route '{route}' is already registered.");
        }
    }

    public bool IsRegistered(string route) => _factories.ContainsKey(route);

    public void Navigate(string route, object? parameter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);

        if (!_factories.TryGetValue(route, out var factory))
        {
            throw new RouteNotFoundException(route);
        }

        var screen = factory(parameter)
            ?? throw new InvalidOperationException($"The factory for route '{route}' returned null.");

        var previousRoute = CurrentRoute;
        Current = screen;
        CurrentRoute = route;

        NavigatedLog(_logger, previousRoute ?? "(start)", route, null);
        Navigated?.Invoke(this, new NavigationEventArgs(route, screen, previousRoute));
    }
}
