using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>تفاصيل الحادث — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class IncidentDetailView : UserControl
{
    public IncidentDetailView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.IncidentDetailViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
