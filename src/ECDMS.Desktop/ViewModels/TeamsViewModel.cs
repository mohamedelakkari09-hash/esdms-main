using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Operations;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// «الفرق والموارد» — الفرق الفعلية بأعضائها وإتاحتها خلف <see cref="ITeamService"/>
/// (team.view/manage/update_availability) والمخزون الفعلي برصيده خلف <see cref="IResourceService"/>
/// (resource.view/manage). التخصيص والاسترجاع من شاشة المهام (إسناد بمهمة).
/// لا حذف جسدي: الأرشفة والتعديل من الخدمة (R-07) — الشاشة تعرض رسائل الرفض كما تأتي.
/// </summary>
public sealed partial class TeamsViewModel : BaseViewModel
{
    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1351, "TeamsActionFailed"),
            "Teams/resources action failed: {Action}");

    private readonly ITeamService _teams;
    private readonly IResourceService _resources;
    private readonly IUserAdminService _users;
    private readonly ISessionService _session;
    private readonly ILogger<TeamsViewModel> _logger;

    public TeamsViewModel(
        ITeamService teams,
        IResourceService resources,
        IUserAdminService users,
        ISessionService session,
        ILogger<TeamsViewModel> logger)
    {
        _teams = teams ?? throw new ArgumentNullException(nameof(teams));
        _resources = resources ?? throw new ArgumentNullException(nameof(resources));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.Teams;

    public override string Title => "الفرق والموارد";

    public ObservableCollection<TeamRow> Teams { get; } = [];

    public ObservableCollection<ResourceRow> Resources { get; } = [];

    public IReadOnlyList<TeamStatusOption> TeamStatusOptions { get; } =
    [
        new("متاح", TeamStatus.Available),
        new("مُوجَّه", TeamStatus.Deployed),
        new("خارج الخدمة", TeamStatus.OffDuty),
    ];

    public IReadOnlyList<ResourceKindOption> ResourceKindOptions { get; } =
    [
        new("مركبة", ResourceKind.Vehicle),
        new("أداة", ResourceKind.Tool),
        new("مادة", ResourceKind.Material),
        new("معدات", ResourceKind.Equipment),
    ];

    public IReadOnlyList<ResourceOwnerOption> ResourceOwnerOptions { get; } =
    [
        new("مِلك البلدية", ResourceOwnerKind.Internal),
        new("مِلك جهة خارجية", ResourceOwnerKind.External),
    ];

    [ObservableProperty]
    private TeamRow? selectedTeam;

    [ObservableProperty]
    private ResourceRow? selectedResource;

    [ObservableProperty]
    private TeamStatusOption? selectedTeamStatus;

    /// <summary>منع قسم الموارد (resource.view) — منفصل عن منع الفرق لأن الصلاحيتان مختلفتان.</summary>
    [ObservableProperty]
    private string resourcesBlockedMessage = string.Empty;

    // — نموذج فريق (إضافة/تعديل): الكود شرط التفرّد عند الإنشاء فقط —
    [ObservableProperty]
    private string teamCode = string.Empty;

    [ObservableProperty]
    private string teamNameAr = string.Empty;

    [ObservableProperty]
    private string teamSpecialty = string.Empty;

    /// <summary>معدِّل الفريق المفتوح — فارغ = وضع الإضافة.</summary>
    [ObservableProperty]
    private Guid? editingTeamId;

    public bool IsEditingTeam => EditingTeamId.HasValue;

    public string TeamFormTitle => IsEditingTeam ? "تعديل بيانات الفريق" : "إضافة فريق جديد";

    // — نموذج مورد (إضافة/تعديل): الرصيد الإجمالي يُحدَّث في Manage —
    [ObservableProperty]
    private string resourceCode = string.Empty;

    [ObservableProperty]
    private string resourceNameAr = string.Empty;

    [ObservableProperty]
    private ResourceKindOption? selectedResourceKind;

    [ObservableProperty]
    private string resourceQuantityText = string.Empty;

    [ObservableProperty]
    private ResourceOwnerOption? selectedResourceOwner;

    [ObservableProperty]
    private string resourceStorageLocation = string.Empty;

    [ObservableProperty]
    private DateTimeOffset? resourceAcquisitionDate;

    [ObservableProperty]
    private int? resourceUsefulLifeYears;

    [ObservableProperty]
    private string resourceOwningDepartment = string.Empty;

    [ObservableProperty]
    private bool resourceIsDedicatedToDisaster;

    [ObservableProperty]
    private ResourceLifeCycleCondition? resourceWearCondition;

    [ObservableProperty]
    private Guid? editingResourceId;

    public IReadOnlyList<ResourceLifeCycleConditionOption> WearConditionOptions { get; } =
    [
        new("ممتاز", ResourceLifeCycleCondition.Excellent),
        new("جيد", ResourceLifeCycleCondition.Good),
        new("مقبول", ResourceLifeCycleCondition.Fair),
        new("سيئ", ResourceLifeCycleCondition.Poor),
        new("خارج الخدمة", ResourceLifeCycleCondition.OutOfService),
    ];

    public bool IsEditingResource => EditingResourceId.HasValue;

    public string ResourceFormTitle => IsEditingResource ? "تعديل مورد (الرصيد الإجمالي)" : "إضافة مورد جديد";

    public ObservableCollection<UserSummary> AvailableUsers { get; } = [];

    [ObservableProperty]
    private UserSummary? selectedUserToAdd;

    [ObservableProperty]
    private string memberRole = string.Empty;

    partial void OnSelectedTeamChanged(TeamRow? value)
    {
        if (value is not null)
        {
            SelectedTeamStatus = TeamStatusOptions.FirstOrDefault(o => o.Status == value.Status);
            _ = LoadAvailableUsersAsync();
        }
    }

    partial void OnEditingTeamIdChanged(Guid? value)
    {
        OnPropertyChanged(nameof(IsEditingTeam));
        OnPropertyChanged(nameof(TeamFormTitle));
    }

    partial void OnEditingResourceIdChanged(Guid? value)
    {
        OnPropertyChanged(nameof(IsEditingResource));
        OnPropertyChanged(nameof(ResourceFormTitle));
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
            var teams = await _teams.ListAsync(actor.Id);

            Teams.Clear();
            foreach (var team in teams)
            {
                Teams.Add(TeamRow.From(team));
            }

            BlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "team.list", ex);
            ErrorMessage = "تعذّر تحميل الفرق — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }

        try
        {
            var resources = await _resources.ListAsync(actor.Id);

            Resources.Clear();
            foreach (var resource in resources)
            {
                Resources.Add(ResourceRow.From(resource));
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
            ErrorMessage = "تعذّر تحميل المخزون — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadAvailableUsersAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        try
        {
            var users = await _users.GetUsersAsync(actor.Id);
            AvailableUsers.Clear();
            foreach (var user in users.Where(u => u.IsActive && !u.IsArchived))
            {
                AvailableUsers.Add(user);
            }
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "users.list", ex);
        }
    }

    [RelayCommand]
    private async Task AddMemberAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedTeam is null || SelectedUserToAdd is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var role = string.IsNullOrWhiteSpace(MemberRole) ? null : MemberRole.Trim();
            var updated = await _teams.AddMemberAsync(actor.Id, SelectedTeam.Id, SelectedUserToAdd.Id, role);

            StatusMessage = $"أُضيف العضو «{SelectedUserToAdd.FullName}» للفريق «{updated.NameAr}».";
            MemberRole = string.Empty;
            SelectedUserToAdd = null;
            await ReloadTeamsAsync(actor.Id);
            SelectedTeam = Teams.FirstOrDefault(t => t.Id == updated.Id);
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
            ActionFailedLog(_logger, "team.add_member", ex);
            ErrorMessage = "تعذّر إضافة العضو — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RemoveMemberAsync(Guid memberUserId)
    {
        var actor = RequireActor();
        if (actor is null || SelectedTeam is null)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _teams.RemoveMemberAsync(actor.Id, SelectedTeam.Id, memberUserId);

            StatusMessage = $"أُزيل العضو من الفريق «{updated.NameAr}».";
            await ReloadTeamsAsync(actor.Id);
            SelectedTeam = Teams.FirstOrDefault(t => t.Id == updated.Id);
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
            ActionFailedLog(_logger, "team.remove_member", ex);
            ErrorMessage = "تعذّر إزالة العضو — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ChangeAvailabilityAsync()
    {
        var actor = RequireActor();
        if (actor is null || SelectedTeam is null)
        {
            return;
        }

        if (SelectedTeamStatus is null)
        {
            ErrorMessage = "اختر الإتاحة الجديدة من القائمة قبل التأكيد.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var updated = await _teams.UpdateAvailabilityAsync(actor.Id, SelectedTeam.Id, SelectedTeamStatus.Status);

            StatusMessage = $"تغيّرت إتاحة الفريق «{updated.NameAr}» إلى «{SelectedTeamStatus.Label}».";
            await ReloadTeamsAsync(actor.Id);
            SelectedTeam = Teams.FirstOrDefault(t => t.Id == updated.Id);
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
            ActionFailedLog(_logger, "team.availability", ex);
            ErrorMessage = "تعذّر تحديث الإتاحة — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void BeginEditTeam()
    {
        if (SelectedTeam is null)
        {
            ErrorMessage = "اختر فريقاً من القائمة لتعديله.";
            return;
        }

        ErrorMessage = string.Empty;
        EditingTeamId = SelectedTeam.Id;
        TeamCode = SelectedTeam.Code;
        TeamNameAr = SelectedTeam.NameAr;
        TeamSpecialty = SelectedTeam.Specialty ?? string.Empty;
    }

    [RelayCommand]
    private async Task SaveTeamAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(TeamCode) && EditingTeamId is null)
        {
            ErrorMessage = "الكود شرط لإنشاء فريق جديد (فريد داخل القاعدة).";
            return;
        }

        if (string.IsNullOrWhiteSpace(TeamNameAr))
        {
            ErrorMessage = "اسم الفريق شرط.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var specialty = string.IsNullOrWhiteSpace(TeamSpecialty) ? null : TeamSpecialty.Trim();

            var saved = EditingTeamId is Guid editingId
                ? await _teams.UpdateAsync(actor.Id, editingId, TeamNameAr.Trim(), specialty, null)
                : await _teams.CreateAsync(actor.Id, TeamCode.Trim(), TeamNameAr.Trim(), specialty, null);

            StatusMessage = EditingTeamId is null
                ? $"أُنشئ الفريق «{saved.NameAr}» بكود {saved.Code}."
                : $"حُفظت تعديلات الفريق «{saved.NameAr}».";

            EditingTeamId = null;
            ClearTeamForm();
            await ReloadTeamsAsync(actor.Id);
            SelectedTeam = Teams.FirstOrDefault(t => t.Id == saved.Id);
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
            ActionFailedLog(_logger, "team.save", ex);
            ErrorMessage = "تعذّر حفظ الفريق — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelTeamEdit()
    {
        EditingTeamId = null;
        ClearTeamForm();
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private void BeginEditResource()
    {
        if (SelectedResource is null)
        {
            ErrorMessage = "اختر مورداً من القائمة لتعديله.";
            return;
        }

        ErrorMessage = string.Empty;
        EditingResourceId = SelectedResource.Id;
        ResourceCode = SelectedResource.Code;
        ResourceNameAr = SelectedResource.NameAr;
        SelectedResourceKind = ResourceKindOptions.FirstOrDefault(k => k.Kind == SelectedResource.Kind);
        ResourceQuantityText = SelectedResource.QuantityTotal.ToString();
        SelectedResourceOwner = ResourceOwnerOptions.FirstOrDefault(o => o.Owner == SelectedResource.OwnerKind);
        ResourceStorageLocation = SelectedResource.StorageLocation ?? string.Empty;
        ResourceAcquisitionDate = SelectedResource.AcquisitionDate;
        ResourceUsefulLifeYears = SelectedResource.UsefulLifeYears;
        ResourceOwningDepartment = SelectedResource.OwningDepartment ?? string.Empty;
        ResourceIsDedicatedToDisaster = SelectedResource.IsDedicatedToDisaster;
        ResourceWearCondition = SelectedResource.WearCondition;
    }

    [RelayCommand]
    private async Task SaveResourceAsync()
    {
        var actor = RequireActor();
        if (actor is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ResourceCode) && EditingResourceId is null)
        {
            ErrorMessage = "الكود شرط لإضافة مورد جديد (فريد داخل القاعدة).";
            return;
        }

        if (string.IsNullOrWhiteSpace(ResourceNameAr))
        {
            ErrorMessage = "اسم المورد شرط.";
            return;
        }

        if (SelectedResourceKind is null || SelectedResourceOwner is null)
        {
            ErrorMessage = "اختر نوع المورد ومِلكيته من القائمتين.";
            return;
        }

        if (!int.TryParse(ResourceQuantityText.Trim(), out var quantityTotal) || quantityTotal < 0)
        {
            ErrorMessage = "الرصيد الإجمالي عدد صحيح غير سالب.";
            return;
        }

        if (ResourceUsefulLifeYears is < 0)
        {
            ErrorMessage = "العمر الافتراضي لا يكون سالباً.";
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        IsBusy = true;

        try
        {
            var saved = await _resources.ManageAsync(
                actor.Id,
                ResourceCode.Trim(),
                ResourceNameAr.Trim(),
                SelectedResourceKind.Kind,
                quantityTotal,
                SelectedResourceOwner.Owner,
                string.IsNullOrWhiteSpace(ResourceStorageLocation) ? null : ResourceStorageLocation.Trim(),
                ResourceAcquisitionDate,
                ResourceUsefulLifeYears,
                string.IsNullOrWhiteSpace(ResourceOwningDepartment) ? null : ResourceOwningDepartment.Trim(),
                ResourceIsDedicatedToDisaster,
                ResourceWearCondition);

            StatusMessage = EditingResourceId is null
                ? $"أُضيف المورد «{saved.NameAr}» ({saved.Code}) للمخزون."
                : $"حُدِّث المورد «{saved.NameAr}» — المتاح {saved.QuantityAvailable} من {saved.QuantityTotal}.";

            EditingResourceId = null;
            ClearResourceForm();
            await ReloadResourcesAsync(actor.Id);
            SelectedResource = Resources.FirstOrDefault(r => r.Id == saved.Id);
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
            ActionFailedLog(_logger, "resource.manage", ex);
            ErrorMessage = "تعذّر حفظ المورد — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelResourceEdit()
    {
        EditingResourceId = null;
        ClearResourceForm();
        ErrorMessage = string.Empty;
    }

    private async Task ReloadTeamsAsync(Guid actorId)
    {
        var teams = await _teams.ListAsync(actorId);

        Teams.Clear();
        foreach (var team in teams)
        {
            Teams.Add(TeamRow.From(team));
        }
    }

    private async Task ReloadResourcesAsync(Guid actorId)
    {
        var resources = await _resources.ListAsync(actorId);

        Resources.Clear();
        foreach (var resource in resources)
        {
            Resources.Add(ResourceRow.From(resource));
        }
    }

    private void ClearTeamForm()
    {
        TeamCode = string.Empty;
        TeamNameAr = string.Empty;
        TeamSpecialty = string.Empty;
    }

    private void ClearResourceForm()
    {
        ResourceCode = string.Empty;
        ResourceNameAr = string.Empty;
        SelectedResourceKind = null;
        ResourceQuantityText = string.Empty;
        SelectedResourceOwner = null;
        ResourceStorageLocation = string.Empty;
        ResourceAcquisitionDate = null;
        ResourceUsefulLifeYears = null;
        ResourceOwningDepartment = string.Empty;
        ResourceIsDedicatedToDisaster = false;
        ResourceWearCondition = null;
    }

    private AuthenticatedUser? RequireActor()
    {
        var actor = _session.Current;
        if (actor is not null)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: الفرق والموارد متاحان لحساب مصادَق عليه بصلاحية team.view/resource.view فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية عرض الفرق.";
        return null;
    }
}

/// <summary>صف فريق للعرض — الإتاحة والأعضاء بترجمات عربية (نصوص وثائق phase-0/04 هـ).</summary>
public sealed record TeamRow(
    Guid Id,
    string Code,
    string NameAr,
    string? Specialty,
    TeamStatus Status,
    IReadOnlyList<TeamMemberView> Members)
{
    public static TeamRow From(TeamView team) =>
        new(team.Id, team.Code, team.NameAr, team.Specialty, team.Status, team.Members);

    public string StatusAr => Status switch
    {
        TeamStatus.Available => "متاح",
        TeamStatus.Deployed => "مُوجَّه",
        TeamStatus.OffDuty => "خارج الخدمة",
        _ => Status.ToString(),
    };

    public string SpecialtyLabel => string.IsNullOrWhiteSpace(Specialty) ? "بلا تخصص مسجّل" : Specialty;

    public string MembersLabel => Members.Count == 0
        ? "بلا أعضاء مسجّلين"
        : string.Join("، ", Members.Select(m => string.IsNullOrWhiteSpace(m.RoleInTeam) ? m.FullName : $"{m.FullName} ({m.RoleInTeam})"));
}

/// <summary>صف مورد للعرض — الرصيد والمِلكية بترجمات عربية.</summary>
public sealed record ResourceRow(
    Guid Id,
    string Code,
    string NameAr,
    ResourceKind Kind,
    int QuantityTotal,
    int QuantityAvailable,
    ResourceOwnerKind OwnerKind,
    string? StorageLocation,
    DateTimeOffset? AcquisitionDate = null,
    int? UsefulLifeYears = null,
    string? OwningDepartment = null,
    bool IsDedicatedToDisaster = false,
    ResourceLifeCycleCondition WearCondition = ResourceLifeCycleCondition.Good)
{
    public static ResourceRow From(ResourceView resource) =>
        new(
            resource.Id,
            resource.Code,
            resource.NameAr,
            resource.Kind,
            resource.QuantityTotal,
            resource.QuantityAvailable,
            resource.OwnerKind,
            resource.StorageLocation,
            resource.AcquisitionDate,
            resource.UsefulLifeYears,
            resource.OwningDepartment,
            resource.IsDedicatedToDisaster,
            resource.WearCondition);

    public string KindAr => Kind switch
    {
        ResourceKind.Vehicle => "مركبة",
        ResourceKind.Tool => "أداة",
        ResourceKind.Material => "مادة",
        ResourceKind.Equipment => "معدات",
        _ => Kind.ToString(),
    };

    public string OwnerAr => OwnerKind == ResourceOwnerKind.External ? "مِلك جهة خارجية" : "مِلك البلدية";

    public string BalanceLabel => $"{QuantityAvailable} متاح من {QuantityTotal}";

    public string AcquisitionDateAr => AcquisitionDate?.ToString("yyyy-MM-dd") ?? "—";

    public string UsefulLifeYearsAr => UsefulLifeYears?.ToString() ?? "—";

    public string OwningDepartmentAr => OwningDepartment ?? "—";

    public string DedicatedToDisasterAr => IsDedicatedToDisaster ? "مخصص للطوارئ" : "متعدد الأغراض";

    public string WearConditionAr => WearCondition switch
    {
        ResourceLifeCycleCondition.Excellent => "ممتاز",
        ResourceLifeCycleCondition.Good => "جيد",
        ResourceLifeCycleCondition.Fair => "مقبول",
        ResourceLifeCycleCondition.Poor => "سيئ",
        ResourceLifeCycleCondition.OutOfService => "خارج الخدمة",
        _ => WearCondition.ToString(),
    };
}

/// <summary>خيار إتاحة فريق.</summary>
public sealed record TeamStatusOption(string Label, TeamStatus Status);

/// <summary>خيار نوع مورد.</summary>
public sealed record ResourceKindOption(string Label, ResourceKind Kind);

/// <summary>خيار مِلكية مورد.</summary>
public sealed record ResourceOwnerOption(string Label, ResourceOwnerKind Owner);

/// <summary>خيار حالة تآكل الأصل.</summary>
public sealed record ResourceLifeCycleConditionOption(string Label, ResourceLifeCycleCondition Condition);
