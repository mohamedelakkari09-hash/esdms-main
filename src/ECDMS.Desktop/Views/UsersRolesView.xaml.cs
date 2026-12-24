using System.Windows;
using System.Windows.Controls;
using ECDMS.Desktop.ViewModels;

namespace ECDMS.Desktop.Views;

/// <summary>
/// شاشة إدارة المستخدمين — لا منطق أعمال؛ مزامنة حقول كلمة المرور اليدوية
/// وطلب التحميل عند ظهور الشاشة (البيانات تُقرأ من القاعدة في ذلك الوقت).
/// </summary>
public partial class UsersRolesView : UserControl
{
    public UsersRolesView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // كل تنقّل ينشئ نموذجاً جديداً، فالتحميل يجري مرة واحدة عند الظهور.
        if (DataContext is UsersRolesViewModel viewModel && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }

    /// <summary>PasswordBox لا يوفّر مصدر ربط نصي، فنُزامن القيمة إلى الـViewModel يدوياً.</summary>
    private void NewPassword_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersRolesViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.NewPassword = box.Password;
        }
    }

    private void ResetPassword_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UsersRolesViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.ResetPasswordInput = box.Password;
        }
    }
}
