using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>الجهات والتنسيق — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class CoordinationView : UserControl
{
    public CoordinationView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.CoordinationViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
