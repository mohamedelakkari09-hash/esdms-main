namespace ECDMS.Application.Identity;

/// <summary>
/// حالة الجلسة الحالية في التطبيق — مصدر واحد للحقيقة عن «من دخل»:
/// مستخدم مصادَق عليه بجلسة، أو وضع عرض صريح (بلا صلاحيات)، أو زائر.
/// شاشة الدخول تُدخل، والشريط العلوي يعرض، وشاشة الخروج تُلغي — ولا شاشة تفترض الحالة بنفسها.
/// </summary>
public interface ISessionService
{
    /// <summary>المستخدم المصادَق عليه، أو <c>null</c> في وضع العرض/الزائر.</summary>
    AuthenticatedUser? Current { get; }

    /// <summary>وضع العرض التجريبي الصريح (بلا مصادقة ولا صلاحيات) — قرار شفاف لا إيهام.</summary>
    bool IsDemoMode { get; }

    /// <summary>هل هناك جلسة مصادَق عليها الآن؟</summary>
    bool IsSignedIn { get; }

    /// <summary>يُبلَّغ عند تغيّر الحالة (دخول/خروج/وضع العرض) لتحديث الواجهة.</summary>
    event EventHandler<SessionStateChangedEventArgs>? StateChanged;

    /// <summary>يصادق الاعتماديات ويثبّت الجلسة، أو يفشل بسبب معلن برسالة عربية جاهزة.</summary>
    Task<AuthResult> SignInAsync(string username, string password, CancellationToken cancellationToken = default);

    /// <summary>يلغي الجلسة على المزوّد (إن وُجدت) ثم يُمحو الحالة المحلية.</summary>
    Task SignOutAsync(CancellationToken cancellationToken = default);

    /// <summary>يدخل وضع العرض الصريح — يُسجَّل كتجربة واجهة لا كدخول ناجح.</summary>
    void EnterDemoMode();

    /// <summary>
    /// يعيد التحقق من الجلسة القائمة ويُنيّض مهلة الخمول (سياسة D-12).
    /// يعيد <c>false</c> إن انتهت الجلسة أو أُلغيت — مع محو الحالة المحلية بشفافية.
    /// </summary>
    Task<bool> KeepAliveAsync(CancellationToken cancellationToken = default);
}

/// <summary>بيانات تغيّر حالة الجلسة — للعرض دون الحاجة لقراءة الحالة من جديد.</summary>
public sealed class SessionStateChangedEventArgs(AuthenticatedUser? user, bool isDemoMode)
    : EventArgs
{
    public AuthenticatedUser? User { get; } = user;

    public bool IsDemoMode { get; } = isDemoMode;
}
