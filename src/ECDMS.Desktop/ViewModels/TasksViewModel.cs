using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Domain.Rules;
using Microsoft.Extensions.Logging;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «المهام والتكليفات» — اختيار حادث فعلي ثم مهامه خلف <see cref="ITaskService"/>:
/// إنشاء برقم TSK-…، وكل انتقال يعرض خيارات الجدول النشط (R-01) بترجمات عربية،
/// إسناد فريق غير متاح = رفض برسالة الخدمة (T-06)، واعتماد الإنجاز يوثّق المعتمِد.
/// وبطاقة تخصيص الموارد للمهمة المختارة: تخصيص يمنع التجاوز (T-07/T-08) واسترجاع.
/// </summary>
public sealed partial class TasksViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1352, "TasksActionFailed"),
            "Tasks screen action failed: {Action}");

    private readonly ITaskService _tasks;
    private readonly IIncidentService _incidents;
    private readonly ITeamService _teams;
    private readonly IResourceService _resources;
    private readonly ISessionService _session;
    private readonly ILogger<TasksViewModel> _logger;

    public TasksViewModel(
        ITaskService tasks,
        IIncidentService incidents,
        ITeamService teams,
        IResourceService resources,
        ISessionService session,
        ILogger<TasksViewModel> logger)
    {
        _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));
        _incidents = incidents ?? throw new ArgumentNullException(nameof(incidents));
        _teams = teams ?? throw new ArgumentNullException(nameof(teams));
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Tasks;

    public override string Title => "المهام والتكليفات";

    public ObservableCollection<IncidentOption> IncidentOptions { get; } = [];

    public ObservableCollection<TaskRow> Tasks { get; } = [];

    public ObservableCollection<TeamOption> TeamOptions { get; } = [];

    public ObservableCollection<ResourceOption> ResourceOptions { get; } = [];

    public ObservableCollection<AllocationRow> Allocations { get; } = [];

    public IReadOnlyList<TaskPriorityOption> PriorityOptions { get; } =
    [
        new("منخفضة", TaskPriority.Low),
        new("عادية", TaskPriority.Normal),
        new("عاجلة", TaskPriority.High),
        new("طارئة", TaskPriority.Critical),
    ];

    [ObservableProperty]
    private IncidentOption? selectedIncident;

    [ObservableProperty]
    private TaskRow? selectedTask;

    /// <summary>خيارات الانتقال المتاحة لحالة المهمة المختارة — من مصفوفة Domain (R-01).</summary>
    [ObservableProperty]
    private IReadOnlyList<TaskStatusOption> transitionOptions = [];

    [ObservableProperty]
    private TaskStatusOption? selectedTransition;

    [ObservableProperty]
    private TeamOption? selectedAssignTeam;

    [ObservableProperty]
    private TeamOption? selectedNewTeam;

    [ObservableProperty]
    private TaskPriorityOption? selectedNewPriority;

    [ObservableProperty]
    private ResourceOption? selectedResource;

    [ObservableProperty]
    private AllocationRow? selectedAllocation;

    /// <summary>منع الإسناد (team.view) — منفصل لأن صلاحية الفرق قد تنعدم لدور غير تنفيذي.</summary>
    [ObservableProperty]
    private string teamsBlockedMessage = string.Empty;

    /// <summary>منع المخزون (resource.view).</summary>
    [ObservableProperty]
    private string resourcesBlockedMessage = string.Empty;

    // — نموذج إنشاء مهمة —
    [ObservableProperty]
    private string newTitle = string.Empty;

    [ObservableProperty]
    private string newDescription = string.Empty;

    [ObservableProperty]
    private string newRequirements = string.Empty;

    // — حقول الانتقال والإسناد والتخصيص —
    [ObservableProperty]
    private string transitionReason = string.Empty;

    [ObservableProperty]
    private string completionReport = string.Empty;

    [ObservableProperty]
    private string approveReason = string.Empty;

    [ObservableProperty]
    private string allocationQuantityText = string.Empty;

    partial void OnSelectedIncidentChanged(IncidentOption? value) => _ = LoadTasksAsync();

    partial void OnSelectedTaskChanged(TaskRow? value)
    {
        TransitionOptions = value is null
            ? []
            : [.. TaskStatusTransitions.AllowedTransitions(value.Status)
                .Select(s => new TaskStatusOption(TaskStatusLabels.Of(s), s))];
        SelectedTransition = null;

        _ = LoadAllocationsAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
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
            var incidents = await _incidents.ListAsync(actor.Id);

            IncidentOptions.Clear();
            foreach (var incident in incidents)
            {
                IncidentOptions.Add(new IncidentOption(incident.Id, incident.ReferenceNo, incident.Title));
            }

            BlockedMessage = string.Empty;
            SelectedIncident ??= IncidentOptions.FirstOrDefault();
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "incident.list", ex);
            ErrorMessage = "تعذّر تحميل الحوادث — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }

        try
        {
            var teams = await _teams.ListAsync(actor.Id);

            TeamOptions.Clear();
            foreach (var team in teams)
            {
                TeamOptions.Add(new TeamOption(team.Id, team.NameAr, team.Status));
            }

            TeamsBlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            TeamsBlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "team.list", ex);
        }

        try
        {
            var resources = await _resources.ListAsync(actor.Id);

            ResourceOptions.Clear();
            foreach (var resource in resources.Where(r => r.OwnerKind == ResourceOwnerKind.Internal))
            {
                ResourceOptions.Add(new ResourceOption(resource.Id, resource.Code, resource.NameAr, resource.QuantityAvailable));
            }

            ResourcesBlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            ResourcesBlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "resource.list", ex);
        }
        finally
        {
            IsBusy = false;
        }

        await LoadTasksAsync();
    }

    [RelayCommand]
    private async Task CreateTaskAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(NewTitle))
        {
            ErrorMessage = "عنوان المهمة شرط.";
            return;
        }

        if (SelectedNewPriority is null)
        {
            ErrorMessage = "اختر أولوية المهمة من القائمة.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var task = await _tasks.CreateAsync(
                actor.Id,
                SelectedIncident.Id,
                NewTitle.Trim(),
                string.IsNullOrWhiteSpace(NewDescription) ? null : NewDescription.Trim(),
                SelectedNewTeam?.Id,
                null,
                SelectedNewPriority.Priority,
                null,
                string.IsNullOrWhiteSpace(NewRequirements) ? null : NewRequirements.Trim());

            StatusMessage = $"أُنشئت المهمة {task.ReferenceNo} — «{task.Title}».";
            NewTitle = string.Empty;
            NewDescription = string.Empty;
            NewRequirements = string.Empty;
            SelectedNewTeam = null;

            await LoadTasksAsync();
            SelectedTask = Tasks.FirstOrDefault(t => t.Id == task.Id);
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
            ActionFailedLog(_logger, "task.create", ex);
            ErrorMessage = "تعذّر إنشاء المهمة — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task TransitionAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedTask is null)
        {
            return;
        }

        if (SelectedTransition is null)
        {
            ErrorMessage = "اختر الانتقال المسموح من القائمة (المسموح فقط يظهر — R-01).";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var reason = string.IsNullOrWhiteSpace(TransitionReason) ? null : TransitionReason.Trim();
            var report = string.IsNullOrWhiteSpace(CompletionReport) ? null : CompletionReport.Trim();

            var updated = await _tasks.TransitionAsync(
                actor.Id, SelectedTask.Id, SelectedTransition.Status, reason, report);

            StatusMessage = $"انتقلت المهمة {updated.ReferenceNo} إلى «{TaskStatusLabels.Of(updated.Status)}».";
            TransitionReason = string.Empty;
            CompletionReport = string.Empty;

            await LoadTasksAsync();
            SelectedTask = Tasks.FirstOrDefault(t => t.Id == updated.Id);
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
            ActionFailedLog(_logger, "task.transition", ex);
            ErrorMessage = "تعذّر تنفيذ الانتقال — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task AssignAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedTask is null)
        {
            return;
        }

        if (SelectedAssignTeam is null)
        {
            ErrorMessage = "اختر الفريق المستلم من القائمة.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _tasks.AssignAsync(actor.Id, SelectedTask.Id, SelectedAssignTeam.Id, null);

            StatusMessage = $"أُسندت المهمة {updated.ReferenceNo} إلى فريق «{updated.TeamName}».";
            await LoadTasksAsync();
            SelectedTask = Tasks.FirstOrDefault(t => t.Id == updated.Id);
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
            ActionFailedLog(_logger, "task.assign", ex);
            ErrorMessage = "تعذّر إسناد المهمة — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApproveCompletionAsync() => await ApproveAsync(approved: true);

    [RelayCommand]
    private async Task RejectCompletionAsync() => await ApproveAsync(approved: false);

    [RelayCommand]
    private async Task AllocateAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedTask is null)
        {
            return;
        }

        if (SelectedResource is null)
        {
            ErrorMessage = "اختر مورداً داخلياً من القائمة.";
            return;
        }

        if (!int.TryParse(AllocationQuantityText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var quantity)
            || quantity <= 0)
        {
            ErrorMessage = "الكمية عدد صحيح موجب.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var allocation = await _resources.AllocateAsync(actor.Id, SelectedResource.Id, SelectedTask.Id, quantity);

            StatusMessage = $"خُصِّصت {allocation.Quantity} من «{allocation.ResourceName}» للمهمة {SelectedTask.ReferenceNo}.";
            AllocationQuantityText = string.Empty;

            await LoadAllocationsAsync();
            SelectedResource = null;
        }
        catch (ForbiddenException ex)
        {
            ResourcesBlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "resource.allocate", ex);
            ErrorMessage = "تعذّر التخصيص — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ReleaseAllocationAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedAllocation is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _resources.ReleaseAsync(actor.Id, SelectedAllocation.Id);

            StatusMessage = $"أُرجِعت كمية «{SelectedAllocation.ResourceName}» — المتاح الآن {updated.QuantityAvailable}.";
            await LoadAllocationsAsync();
        }
        catch (ForbiddenException ex)
        {
            ResourcesBlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "resource.release", ex);
            ErrorMessage = "تعذّر الاسترجاع — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ApproveAsync(bool approved)
    {
        var actor = RequireActor();
        if (actor is null || SelectedTask is null)
        {
            return;
        }

        var reason = string.IsNullOrWhiteSpace(ApproveReason) ? null : ApproveReason.Trim();
        if (!approved && reason is null)
        {
            ErrorMessage = "رفض الاعتماد يتطلب سبباً مكتوباً يبقى مع المهمة.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _tasks.ApproveCompletionAsync(actor.Id, SelectedTask.Id, approved, reason);

            StatusMessage = approved
                ? $"اعتُمد إنجاز المهمة {updated.ReferenceNo}."
                : $"رُفض اعتماد المهمة {updated.ReferenceNo} وعادت إلى العمل.";
            ApproveReason = string.Empty;

            await LoadTasksAsync();
            SelectedTask = Tasks.FirstOrDefault(t => t.Id == updated.Id);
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
            ActionFailedLog(_logger, "task.approve", ex);
            ErrorMessage = "تعذّر اعتماد الإنجاز — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadTasksAsync()
    {
        var actor = _session.Current;
        if (actor is null || SelectedIncident is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var tasks = await _tasks.ListForIncidentAsync(actor.Id, SelectedIncident.Id);

            Tasks.Clear();
            foreach (var task in tasks)
            {
                Tasks.Add(TaskRow.From(task));
            }

            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "task.list", ex);
            ErrorMessage = "تعذّر تحميل مهام الحادث — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAllocationsAsync()
    {
        var actor = _session.Current;
        if (actor is null || SelectedTask is null)
        {
            Allocations.Clear();
            return;
        }

        try
        {
            var allocations = await _resources.ListForTaskAsync(actor.Id, SelectedTask.Id);

            Allocations.Clear();
            foreach (var allocation in allocations)
            {
                Allocations.Add(AllocationRow.From(allocation));
            }
        }
        catch (ForbiddenException ex)
        {
            ResourcesBlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "resource.list_for_task", ex);
        }
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: المهام والتخصيص متاحان لحساب مصادَق عليه بصلاحيات task.*/resource.allocate فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض المهام.";
        return null;
    }
}

/// <summary>صف مهمة للعرض — الحالة والأولوية والإسناد بترجمات عربية (نصوص 04 د).</summary>
public sealed record TaskRow(
    Guid Id,
    string ReferenceNo,
    string Title,
    Guid IncidentId,
    TaskStatus Status,
    TaskPriority Priority,
    string? TeamName,
    DateTimeOffset? DueAt,
    string? CompletionReport)
{
    public static TaskRow From(TaskView task) =>
        new(
            task.Id, task.ReferenceNo, task.Title, task.IncidentId,
            task.Status, task.Priority, task.TeamName, task.DueAt, task.CompletionReport);

    public string StatusAr => TaskStatusLabels.Of(Status);

    public string PriorityAr => TaskPriorityLabels.Of(Priority);

    public string TeamLabel => string.IsNullOrWhiteSpace(TeamName) ? "بلا فريق" : TeamName;

    public string DueLabel => DueAt is null ? "بلا موعد نهائي" : DueAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string CompletionLabel => string.IsNullOrWhiteSpace(CompletionReport) ? "بلا تقرير إنجاز" : CompletionReport;
}

/// <summary>سطر تخصيص مورد للمهمة — الكمية وحالة السريان.</summary>
public sealed record AllocationRow(
    Guid Id,
    string ResourceCode,
    string ResourceName,
    int Quantity,
    DateTimeOffset AllocatedAt,
    bool IsReturned)
{
    public static AllocationRow From(ResourceAllocationView allocation) =>
        new(
            allocation.Id, allocation.ResourceCode, allocation.ResourceName,
            allocation.Quantity, allocation.AllocatedAt, allocation.IsReturned);

    public string AllocatedLabel => AllocatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public string StateLabel => IsReturned ? "مُرجَع" : "ساري";
}

/// <summary>خيار انتقال حالة مهمة بترجمته العربية.</summary>
public sealed record TaskStatusOption(string Label, TaskStatus Status);

/// <summary>خيار أولوية مهمة بترجمته العربية.</summary>
public sealed record TaskPriorityOption(string Label, TaskPriority Priority);

/// <summary>خيار فريق في قوائم الإسناد — يحمل الإتاحة لتمييز «خارج الخدمة» في القائمة.</summary>
public sealed record TeamOption(Guid Id, string NameAr, TeamStatus Status)
{
    public string DisplayLabel => Status == TeamStatus.OffDuty ? $"{NameAr} (خارج الخدمة)" : NameAr;
}

/// <summary>خيار مورد داخلي في قائمة التخصيص — يحمل المتاح.</summary>
public sealed record ResourceOption(Guid Id, string Code, string NameAr, int QuantityAvailable)
{
    public string DisplayLabel => $"{Code} — {NameAr} (متاح {QuantityAvailable})";
}

/// <summary>قاموس حالات مهمة بالعربية — نصوص 04 د (تُنقل لاحقاً لبيانات مرجعية).</summary>
public static class TaskStatusLabels
{
    public static string Of(TaskStatus status) => status switch
    {
        TaskStatus.New => "جديدة",
        TaskStatus.Assigned => "مُسندة",
        TaskStatus.InProgress => "قيد التنفيذ",
        TaskStatus.OnHold => "معلّقة",
        TaskStatus.WaitingExternal => "بانتظار جهة خارجية",
        TaskStatus.Completed => "منجزة",
        TaskStatus.Cancelled => "ملغاة",
        _ => status.ToString(),
    };
}

/// <summary>قاموس أولويات المهام بالعربية — نصوص التصميم.</summary>
public static class TaskPriorityLabels
{
    public static string Of(TaskPriority priority) => priority switch
    {
        TaskPriority.Low => "منخفضة",
        TaskPriority.Normal => "عادية",
        TaskPriority.High => "عاجلة",
        TaskPriority.Critical => "طارئة",
        _ => priority.ToString(),
    };
}
