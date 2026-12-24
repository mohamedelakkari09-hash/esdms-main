using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>تقييم المخاطر — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class RiskView : UserControl
{
    public RiskView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.RiskViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
