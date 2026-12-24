using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Desktop.Views.Dialogs;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// شاشة «البيانات المرجعية» — القوائم المزروعة من قاعدة البيانات تُعرض وتُحرَّر عبر
/// <see cref="IReferenceDataService"/>: تعديل وتفعيل/تعطيل بصلاحية <c>refdata.manage</c>،
/// والحذف الجسدي يظهر فقط لدور sys_admin (وتمنعه الخدمة أيضاً — العرض تحسين لا ضمانة).
/// لا بنود وهمية ولا قيم مخترعة: كل صف من reference_data.
/// </summary>
public sealed partial class ReferenceDataViewModel : BaseViewModel
{
    /// <summary>عنصر «الكل» في قائمة الأنواع — تصفية العرض فقط لا قيمة مخزّنة.</summary>
    public const string AllTypesLabel = "كل الأنواع";

    private static readonly Action<ILogger, Exception?> LoadFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1301, "ReferenceDataLoadFailed"),
            "Failed to load reference data");

    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1302, "ReferenceDataActionFailed"),
            "Reference data action failed: {Action}");

    private readonly IReferenceDataService _service;
    private readonly ISessionService _session;
    private readonly ILogger<ReferenceDataViewModel> _logger;

    private IReadOnlyList<ReferenceItem> _allItems = [];

    public ReferenceDataViewModel(
        IReferenceDataService service,
        ISessionService session,
        ILogger<ReferenceDataViewModel> logger)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.ReferenceData;

    public override string Title => "البيانات المرجعية";

    public ObservableCollection<string> Types { get; } = [];

    public ObservableCollection<ReferenceItem> Items { get; } = [];

    /// <summary>هل المنفّذ مسؤول نظام؟ (للعرض فقط — الخدمة تفرضها باستقلال عن الواجهة).</summary>
    [ObservableProperty]
    private bool isSysAdmin;

    [ObservableProperty]
    private string? selectedType;

    [ObservableProperty]
    private ReferenceItem? selectedItem;

    // حقول تعديل البند المحدد
    [ObservableProperty]
    private string editNameAr = string.Empty;

    [ObservableProperty]
    private string editNameEn = string.Empty;

    [ObservableProperty]
    private int editSort;

    [ObservableProperty]
    private bool editIsActive = true;

    // حقول إضافة بند جديد
    [ObservableProperty]
    private string newRtype = string.Empty;

    [ObservableProperty]
    private string newCode = string.Empty;

    [ObservableProperty]
    private string newNameAr = string.Empty;

    [ObservableProperty]
    private string newNameEn = string.Empty;

    [ObservableProperty]
    private int newSort;

    partial void OnSelectedTypeChanged(string? value) => ApplyFilter();

    partial void OnSelectedItemChanged(ReferenceItem? value)
    {
        if (value is null)
        {
            return;
        }

        EditNameAr = value.NameAr;
        EditNameEn = value.NameEn ?? string.Empty;
        EditSort = value.Sort;
        EditIsActive = value.IsActive;
        NewRtype = value.Rtype; // الافتراضي: إضافة بند ضمن النوع المحدد
    }

    /// <summary>يحمّل الأنواع والبنود — يُستدعى عند فتح الشاشة.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        SelectedItem = null;
        _allItems = [];

        var actor = _session.Current;
        if (actor is null)
        {
            BlockedMessage = _session.IsDemoMode
                ? "وضع العرض: إدارة القوائم المرجعية متاحة لحساب مصادَق عليه بصلاحية refdata.manage فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية إدارة البيانات المرجعية.";
            Types.Clear();
            Items.Clear();
            return;
        }

        IsSysAdmin = actor.Roles.Contains("sys_admin", StringComparer.Ordinal);
        IsBusy = true;

        try
        {
            var types = await _service.GetTypesAsync(actor.Id);
            var items = await _service.GetItemsAsync(actor.Id, rtype: null);

            Types.Clear();
            Types.Add(AllTypesLabel);
            foreach (var type in types)
            {
                Types.Add(type);
            }

            _allItems = items;
            ApplyFilter();

            SelectedType ??= AllTypesLabel;
            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            LoadFailedLog(_logger, ex);
            ErrorMessage = "تعذّر تحميل القوائم المرجعية — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UpdateItemAsync()
    {
        if (SelectedItem is null)
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _service.UpdateItemAsync(
                actor.Id, SelectedItem.Id, EditNameAr, EditNameEn, EditSort, EditIsActive);

            StatusMessage = $"تم تحديث بند «{updated.NameAr}» ({updated.Rtype}/{updated.Code}) وسُجِّل في التدقيق.";
            await ReloadItemsAsync(actor.Id);
            SelectedItem = Items.FirstOrDefault(i => i.Id == updated.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "refdata.updated", ex);
            ErrorMessage = "تعذّر حفظ التعديلات — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task AddItemAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var created = await _service.AddItemAsync(
                actor.Id,
                new AddReferenceItemRequest(NewRtype, NewCode, NewNameAr, NewNameEn, NewSort));

            StatusMessage = $"تمت إضافة البند «{created.NameAr}» ضمن النوع «{created.Rtype}» وسُجِّل في التدقيق.";
            NewCode = string.Empty;
            NewNameAr = string.Empty;
            NewNameEn = string.Empty;
            NewSort = 0;

            await ReloadItemsAsync(actor.Id);
            SelectedType = AllTypesLabel;
            SelectedItem = Items.FirstOrDefault(i => i.Id == created.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "refdata.added", ex);
            ErrorMessage = "تعذّر إضافة البند — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteItemAsync()
    {
        if (SelectedItem is null)
        {
            return;
        }

        if (!ConfirmDialog.Ask("تأكيد حذف بند مرجعي",
            $"هل أنت متأكد من حذف البند «{SelectedItem.NameAr}» ({SelectedItem.Rtype}/{SelectedItem.Code})؟",
            detail: "يُحذف السجل من reference_data مع سجل تدقيق إضافة-فقط. لا يمكن التراجع عن الحذف."))
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var target = SelectedItem;
            await _service.DeleteItemAsync(actor.Id, target.Id);

            StatusMessage = $"حُذف البند «{target.NameAr}» ({target.Rtype}/{target.Code}) بسجل تدقيق.";
            SelectedItem = null;
            await ReloadItemsAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // منها رفض الحذف لغير sys_admin — رسالة صريحة تُعرض كما هي.
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "refdata.deleted", ex);
            ErrorMessage = "تعذّر حذف البند — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private AuthenticatedUser? RequireActor()
    {
        if (_session.Current is { } actor)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: هذه الإجراءات متاحة لحساب مصادَق عليه بصلاحية refdata.manage فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية إدارة البيانات المرجعية.";
        return null;
    }

    private async Task ReloadItemsAsync(Guid actorId)
    {
        _allItems = await _service.GetItemsAsync(actorId, rtype: null);
        ApplyFilter();
    }

    /// <summary>يطبّق تصفية النوع الحالية على العرض فقط — البيانات كاملة في الذاكرة.</summary>
    private void ApplyFilter()
    {
        Items.Clear();

        var filter = SelectedType;
        foreach (var item in _allItems)
        {
            if (filter is null || filter == AllTypesLabel
                || string.Equals(item.Rtype, filter, StringComparison.Ordinal))
            {
                Items.Add(item);
            }
        }
    }
}
