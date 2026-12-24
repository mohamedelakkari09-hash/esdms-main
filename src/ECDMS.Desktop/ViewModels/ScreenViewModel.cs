using ECDMS.Application.Screens;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// شاشة عامة في الهيكل الأساسي: عنوان ووصف وحالة توفّر المحتوى.
/// لا تعرض أرقاماً ولا بيانات وهمية — كل شاشة تصرّح صراحة بما بُني وما سيأتي (قاعدة 18).
/// </summary>
public sealed class ScreenViewModel : IScreenViewModel
{
    public ScreenViewModel(string route, string title, string icon, string description, string availabilityNote)
    {
        Route = route;
        Title = title;
        Icon = icon;
        Description = description;
        AvailabilityNote = availabilityNote;
    }

    public string Route { get; }

    public string Title { get; }

    /// <summary>أيقونة (رمز Unicode) تُعرض في القائمة الجانبية ورأس الشاشة.</summary>
    public string Icon { get; }

    /// <summary>الوصف الوظيفي للشاشة كما في وثائق التصميم.</summary>
    public string Description { get; }

    /// <summary>حالة المحتوى الفعلي — نص صريح يمنع أي إيهام بوظيفة غير منفّذة.</summary>
    public string AvailabilityNote { get; }
}
