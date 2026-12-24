using System.Windows;
using System.Windows.Controls;
using ECDMS.Desktop.ViewModels;

namespace ECDMS.Desktop.Views;

/// <summary>
/// شاشة القوائم المرجعية — لا منطق أعمال؛ تطلب التحميل عند الظهور (البيانات من القاعدة حينها).
/// </summary>
public partial class ReferenceDataView : UserControl
{
    public ReferenceDataView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // كل تنقّل ينشئ نموذجاً جديداً، فالتحميل يجري مرة واحدة عند الظهور.
        if (DataContext is ReferenceDataViewModel viewModel && viewModel.LoadCommand is { IsRunning: false })
        {
            viewModel.LoadCommand.Execute(null);
        }
    }
}
