using ECDMS.Application.Screens;

namespace ECDMS.Application.Navigation;

/// <summary>حقائق حدث التنقل بين الشاشات.</summary>
public sealed class NavigationEventArgs : EventArgs
{
    public NavigationEventArgs(string route, IScreenViewModel screen, string? previousRoute)
    {
        Route = route;
        Screen = screen;
        PreviousRoute = previousRoute;
    }

    public string Route { get; }

    public IScreenViewModel Screen { get; }

    public string? PreviousRoute { get; }
}
