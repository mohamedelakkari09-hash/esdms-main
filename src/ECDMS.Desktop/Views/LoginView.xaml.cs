using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using ECDMS.Desktop.ViewModels;

namespace ECDMS.Desktop.Views;

/// <summary>شاشة تسجيل الدخول — لا منطق أعمال؛ المزامنة اليدوية للـPasswordBox فقط.</summary>
public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is LoginViewModel vm && !string.IsNullOrWhiteSpace(vm.LogoPath))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(vm.LogoPath, UriKind.RelativeOrAbsolute);
                bitmap.EndInit();
                LogoImage.Source = bitmap;
                LogoFallback.Visibility = Visibility.Collapsed;
            }
            catch
            {
                LogoImage.Source = null;
                LogoFallback.Visibility = Visibility.Visible;
            }
        }
        else
        {
            LogoImage.Source = null;
            LogoFallback.Visibility = Visibility.Visible;
        }
    }

    /// <summary>PasswordBox لا يوفّر مصدر ربط نصي، فنُزامن القيمة إلى الـViewModel يدوياً.</summary>
    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.Password = box.Password;
        }
    }
}
