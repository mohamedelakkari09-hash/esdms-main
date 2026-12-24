using CommunityToolkit.Mvvm.ComponentModel;
using ECDMS.Application.Screens;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// قاعدة مشتركة لجميع ViewModels — توفر خصائص الحالة الموحدة (IsBusy، الرسائل، التنقل).
/// يزيل التكرار في 18 ViewModel ويوحد سلوك التحميل والأخطاء.
/// </summary>
public abstract partial class BaseViewModel : ObservableObject, IScreenViewModel
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string blockedMessage = string.Empty;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private string missingMessage = string.Empty;

    /// <summary>
    /// عكس IsBusy — يستخدم في IsEnabled للأزرار لمنع double-submit أثناء التحميل.
    /// </summary>
    public bool IsNotBusy => !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsNotBusy));
    }

    /// <summary>
    /// مسح جميع رسائل الحالة دفعة واحدة.
    /// </summary>
    protected void ClearMessages()
    {
        BlockedMessage = string.Empty;
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        MissingMessage = string.Empty;
    }

    /// <summary>
    /// تعيين رسالة خطأ مع مسح الرسائل الأخرى.
    /// </summary>
    protected void SetError(string message)
    {
        ErrorMessage = message;
        StatusMessage = string.Empty;
    }

    /// <summary>
    /// تعيين رسالة حالة معلوماتية.
    /// </summary>
    protected void SetStatus(string message)
    {
        StatusMessage = message;
        ErrorMessage = string.Empty;
    }

    /// <summary>
    /// تعيين رسالة حظر (صلاحية/جلسة).
    /// </summary>
    protected void SetBlocked(string message)
    {
        BlockedMessage = message;
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
    }

    /// <summary>
    /// تعيين رسالة عدم وجود بيانات/معرّف.
    /// </summary>
    protected void SetMissing(string message)
    {
        MissingMessage = message;
        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
    }

    // تنفيذ IScreenViewModel — يجب أن تُoverride في الفئة المشتقة
    public abstract string Route { get; }
    public abstract string Title { get; }
}