using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ECDMS.Desktop.Views.Dialogs;

/// <summary>نافذة تأكيد للإجراءات الحساسة (إغلاق حادث، رفض اعتماد، أرشفة، إلخ).</summary>
public partial class ConfirmationDialog : Window
{
    public ConfirmationDialog(string title, string message, string? detail = null)
    {
        InitializeComponent();
        DataContext = new ConfirmationViewModel(title, message, detail, this);
    }
}

/// <summary>نظير بيانات لنافذة التأكيد.</summary>
public partial class ConfirmationViewModel : ObservableObject
{
    private readonly Window _owner;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string message = string.Empty;

    [ObservableProperty]
    private string detail = string.Empty;

    public ConfirmationViewModel(string title, string message, string? detail, Window owner)
    {
        Title = title;
        Message = message;
        Detail = detail ?? string.Empty;
        _owner = owner;
    }

    [RelayCommand]
    private void Confirm()
    {
        _owner.DialogResult = true;
        _owner.Close();
    }

    [RelayCommand]
    private void Cancel()
    {
        _owner.DialogResult = false;
        _owner.Close();
    }
}

/// <summary>فئة مساعدة لعرض نافذة تأكيد من ViewModel.</summary>
public static class ConfirmDialog
{
    /// <summary>يعرض نافذة.confirmation ويعيد true إذا أكّد المستخدم، false إذا ألغى.</summary>
    public static bool Ask(string title, string message, Window? owner = null, string? detail = null)
    {
        var dialog = new ConfirmationDialog(title, message, detail)
        {
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        return dialog.ShowDialog() == true;
    }
}
