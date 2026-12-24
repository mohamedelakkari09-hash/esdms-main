using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>الفرق والموارد — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class TeamsView : UserControl
{
    public TeamsView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.TeamsViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
