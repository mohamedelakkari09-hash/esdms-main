using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>مركز البلاغات — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class ReportsCenterView : UserControl
{
    public ReportsCenterView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // كل تنقّل ينشئ نموذجاً جديداً، فالتحميل يجري مرة واحدة عند الظهور.
        if (DataContext is ViewModels.ReportsCenterViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
