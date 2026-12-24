namespace ECDMS.Application.Navigation;

/// <summary>تنقّل إلى مسار غير مسجَّل — خطأ برمجي يُسجَّل ويمنع عرض شاشة غير مهيأة.</summary>
public sealed class RouteNotFoundException : InvalidOperationException
{
    public RouteNotFoundException(string route)
        : base($"No screen is registered for route '{route}'.")
    {
        Route = route;
    }

    public string Route { get; }
}
