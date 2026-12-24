using ECDMS.Application.Screens;

namespace ECDMS.Application.Navigation;

/// <summary>
/// خدمة تنقل ViewModel-first: المسارات تُسجَّل مرة عند الإقلاع وتُنفَّذ من الواجهة.
/// المنطق هنا في طبقة التطبيق ليُختبر بلا WPF (ADR-002).
/// </summary>
public interface INavigationService
{
    /// <summary>الشاشة المعروضة حالياً أو <c>null</c> قبل أول تنقّل.</summary>
    IScreenViewModel? Current { get; }

    string? CurrentRoute { get; }

    /// <summary>يُرفع بعد تغيير الشاشة — تستمع الواجهة لتحديث العنوان وحالة القائمة.</summary>
    event EventHandler<NavigationEventArgs>? Navigated;

    /// <summary>تسجيل مسار مع مصنع إنشاء الشاشة. إعادة التسجيل لنفس المسار خطأ.</summary>
    void Register(string route, Func<object?, IScreenViewModel> factory);

    bool IsRegistered(string route);

    /// <summary>ينتقل إلى المسار؛ يرمي <see cref="RouteNotFoundException"/> إن لم يكن مسجَّلاً.</summary>
    void Navigate(string route, object? parameter = null);
}
