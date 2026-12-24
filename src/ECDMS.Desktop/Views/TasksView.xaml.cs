using System.Windows;
using System.Windows.Controls;

namespace ECDMS.Desktop.Views;

/// <summary>المهام والتكليفات — لا منطق أعمال؛ طلب التحميل عند ظهور الشاشة فقط.</summary>
public partial class TasksView : UserControl
{
    public TasksView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.TasksViewModel viewModel
            && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
