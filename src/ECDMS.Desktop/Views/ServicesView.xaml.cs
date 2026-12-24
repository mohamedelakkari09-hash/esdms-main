using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>الخدمات البلدية — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class ServicesView : UserControl
{
    public ServicesView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ServicesViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
