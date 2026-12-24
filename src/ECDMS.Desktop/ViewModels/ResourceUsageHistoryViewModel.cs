using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «سجل استخدام المورد» — يعرض تخصيصات مورد واحد عبر كل المهام عبر الزمن.
/// يقرأ خلف <see cref="IResourceService.ListForResourceAsync"/> مع صلاحية <c>resource.view</c>.
/// </summary>
public sealed partial class ResourceUsageHistoryViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1371, "ResourceHistoryFailed"),
            "Resource history action failed: {Action}");

    private readonly IResourceService _resources;
    private readonly ISessionService _session;
    private readonly ILogger<ResourceUsageHistoryViewModel> _logger;

    public ResourceUsageHistoryViewModel(
        IResourceService resources,
        ISessionService session,
        ILogger<ResourceUsageHistoryViewModel> logger)
    {
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.ResourceUsageHistory;

    public override string Title => "سجل استخدام المورد";

    public ObservableCollection<ResourceAllocationRow> Allocations { get; } = [];

    [ObservableProperty]
    private ResourceHistoryOption? selectedResource;

    public ObservableCollection<ResourceHistoryOption> ResourceOptions { get; } = [];

    partial void OnSelectedResourceChanged(ResourceHistoryOption? value)
    {
        if (value is not null)
        {
            _ = LoadAllocationsAsync(value.Id);
        }
        else
        {
            Allocations.Clear();
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        ClearMessages();
        IsBusy = true;

        try
        {
            var resources = await _resources.ListAsync(actor.Id);

            ResourceOptions.Clear();
            foreach (var resource in resources)
            {
                ResourceOptions.Add(new ResourceHistoryOption(resource.Id, resource.Code, resource.NameAr, resource.Kind, resource.QuantityTotal, resource.QuantityAvailable));
            }

            SetBlocked(string.Empty);
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "resource.list", ex);
            SetError("تعذّر تحميل قائمة الموارد — راجع سجل الأخطاء.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAllocationsAsync(Guid resourceId)
    {
        var actor = _session.Current;
        if (actor is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var allocations = await _resources.ListForResourceAsync(actor.Id, resourceId);

            Allocations.Clear();
            foreach (var alloc in allocations)
            {
                Allocations.Add(new ResourceAllocationRow(
                    alloc.Id,
                    alloc.ResourceCode,
                    alloc.ResourceName,
                    alloc.TaskId,
                    alloc.Quantity,
                    alloc.AllocatedAt,
                    alloc.IsReturned));
            }
        }
        catch (ForbiddenException ex)
        {
            SetBlocked(ex.Message);
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "resource.history", ex);
            SetError("تعذّر تحميل سجل استخدام المورد — راجع سجل الأخطاء.");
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

        SetBlocked(_session.IsDemoMode
            ? "وضع العرض: سجل استخدام المورد متاح لحساب مصادَق عليه بصلاحية resource.view فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الموارد.");
        return null;
    }
}

/// <summary>خيار مورد للـ ComboBox.</summary>
    public sealed record ResourceHistoryOption(Guid Id, string Code, string NameAr, ResourceKind Kind, int QuantityTotal, int QuantityAvailable);

    /// <summary>صف تخصيص للعرض في الجدول.</summary>
    public sealed record ResourceAllocationRow(
    Guid Id,
    string ResourceCode,
    string ResourceName,
    Guid TaskId,
    int Quantity,
    DateTimeOffset AllocatedAt,
    bool IsReturned)
{
    public string AllocatedLabel => AllocatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string StatusLabel => IsReturned ? "مُرجَع" : "ساري";
}