using CommunityToolkit.Mvvm.ComponentModel;

namespace ECDMS.Desktop.Shell;

/// <summary>عنصر القائمة الجانبية مع تمييز المسار الحالي.</summary>
public sealed partial class NavItemViewModel : ObservableObject
{
    public NavItemViewModel(string route, string title, string icon)
    {
        Route = route;
        Title = title;
        Icon = icon;
    }

    public string Route { get; }

    public string Title { get; }

    public string Icon { get; }

    [ObservableProperty]
    private bool isCurrent;
}
