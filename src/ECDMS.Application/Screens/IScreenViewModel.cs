namespace ECDMS.Application.Screens;

/// <summary>
/// العقد المشترك بين شاشات الواجهة وخدمة التنقل في طبقة التطبيق:
/// كل شاشة معرَّفة بمسار دائم وعنوان يُعرض في الشريط العلوي.
/// </summary>
public interface IScreenViewModel
{
    /// <summary>مسار دائم ثابت (من <see cref="Navigation.ScreenRoutes"/>) — يُستخدم في التنقل والسجل.</summary>
    string Route { get; }

    /// <summary>عنوان الشاشة بالعربية كما يظهر في الواجهة.</summary>
    string Title { get; }
}
