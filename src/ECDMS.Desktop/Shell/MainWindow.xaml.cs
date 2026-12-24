using System.Windows;

namespace ECDMS.Desktop.Shell;

/// <summary>
/// نافذة الإطار العام — لا منطق إطلاقاً هنا؛ كل السلوك في <see cref="ShellViewModel"/>
/// (فصل التصميم عن المنطق — متطلب 8 / ADR-002).
/// DataContext تعيّنه جذر التكوين (App) بعد إنشائها.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
