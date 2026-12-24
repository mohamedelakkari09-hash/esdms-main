using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «شاشة إعدادات النظام» — الإعدادات عبر <c>system_settings</c> (settings.manage — المتطلب 16 ج 06):
/// عرض وتعديل الإعدادات العادية فقط، الإعدادات الحساسة لا تُعدل في V1، والتغيير يُدوّن في التدقيق.
/// </summary>
public sealed partial class SettingsViewModel : BaseViewModel
{
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1381, "SettingsActionFailed"),
            "Settings screen action failed: {Action}");
    private readonly ISettingsService _settings;
    private readonly ISessionService _session;
    private readonly ILogger<SettingsViewModel> _logger;

    public SettingsViewModel(
        ISettingsService settings,
        ISessionService session,
        ILogger<SettingsViewModel> logger)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Settings;

    public override string Title => "إعدادات النظام";

    public ObservableCollection<SettingRow> Settings { get; } = [];

    [ObservableProperty]
    private SettingRow? selectedSetting;

    [ObservableProperty]
    private string editValue = string.Empty;

    partial void OnSelectedSettingChanged(SettingRow? value)
    {
        EditValue = value?.ValueJson ?? string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            SetBlocked(_session.IsDemoMode
                ? "إيقاف مؤقت: إعدادات النظام — لا يمكنك عرض الإعدادات لأنك لا تملك صلاحية settings.manage."
                : "لا يمكن عرض الأرقام — لا يمكنك عرض الإعدادات (حاجة لصلاحيات عرض كافية).");
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var selectedKey = SelectedSetting?.Key;
            var rows = await _settings.ListAsync(actor.Id);

            Settings.Clear();
            foreach (var row in rows)
            {
                Settings.Add(SettingRow.From(row));
            }

            SelectedSetting = Settings.FirstOrDefault(s => s.Key == selectedKey) ?? Settings.FirstOrDefault();
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "settings.list", ex);
            SetError("فشل تحميل الإعدادات — تحقق من سجل الأخطاء أو التحقق من اتصالك بقاعدة البيانات.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var actor = _session.Current;
        if (actor is null || SelectedSetting is null)
        {
            return;
        }

        if (SelectedSetting.IsSensitive)
        {
            SetError("الإعدادات الحساسة لا تُعدل في V1.");
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var updated = await _settings.UpdateAsync(actor.Id, SelectedSetting.Key, EditValue.Trim());

            SetStatus($"تم تحديث الإعداد {updated.Key} من قبل {updated.UpdatedByUsername}.");
            SelectedSetting.ValueJson = updated.ValueJson;
            SelectedSetting.UpdatedLabel = updated.UpdatedByUsername is null
                ? updated.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : $"{updated.UpdatedAt.ToLocalTime():yyyy-MM-dd HH:mm} — {updated.UpdatedByUsername}";
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (DomainException ex)
        {
            SetError(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "settings.update", ex);
            SetError("فشل حفظ الإعداد — تحقق من الاتصال أو الصلاحية.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ChangeLogo()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "اختيار شعار التطبيق",
            Filter = "ملفات الصور (*.png;*.jpg;*.jpeg;*.ico;*.bmp)|*.png;*.jpg;*.jpeg;*.ico;*.bmp|جميع الملفات (*.*)|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                var configPath = System.IO.Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json");
                string json;
                if (System.IO.File.Exists(configPath))
                {
                    json = System.IO.File.ReadAllText(configPath);
                }
                else
                {
                    json = "{}";
                }

                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var root = doc.RootElement;

                var logoPath = dialog.FileName;

                // Build new JSON with LogoPath
                var jsonOptions = JsonOptions;
                var newJson = System.Text.Json.JsonSerializer.Serialize(new
                {
                    ConnectionStrings = root.TryGetProperty("ConnectionStrings", out var cs) ? cs : (object?)null,
                    Bootstrap = root.TryGetProperty("Bootstrap", out var bs) ? bs : (object?)null,
                    Application = new { LogoPath = logoPath }
                }, jsonOptions);

                System.IO.File.WriteAllText(configPath, newJson);
                SetStatus($"تم تغيير الشعار بنجاح. المسار المحفوظ: {logoPath}");
            }
            catch (Exception ex)
            {
                ActionFailedLog(_logger, "logo.change", ex);
                SetError("فشل تغيير الشعار — تحقق من المسار أو الصلاحية.");
            }
        }
    }
}

/// <summary>صف إعداد — رقم العرض والوصف من قاعدة البيانات (المتطلب 04 ج).</summary>
public sealed partial class SettingRow : ObservableObject
{
    [ObservableProperty]
    private string valueJson = string.Empty;

    public required string Key { get; init; }

    public required bool IsSensitive { get; init; }

    public required string DescriptionAr { get; init; }

    [ObservableProperty]
    private string updatedLabel = string.Empty;

    public static SettingRow From(SettingView view) => new()
    {
        Key = view.Key,
        ValueJson = view.ValueJson,
        IsSensitive = view.IsSensitive,
        DescriptionAr = view.DescriptionAr ?? string.Empty,
        UpdatedLabel = view.UpdatedByUsername is null
            ? view.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : $"{view.UpdatedAt.ToLocalTime():yyyy-MM-dd HH:mm} — {view.UpdatedByUsername}",
    };
}
