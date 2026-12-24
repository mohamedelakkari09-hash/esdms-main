using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Application.Navigation;
using ECDMS.Application.Screens;
using ECDMS.Domain.Common;
using Microsoft.Extensions.Logging;

namespace ECDMS.Desktop.ViewModels;

/// <summary>
/// شاشة «المستخدمون والصلاحيات» — بياناتها كلها من القاعدة عبر <see cref="IUserAdminService"/>
/// و<see cref="IRoleAdminService"/>، وليست قيماً ثابتة: منع الإقفال الذاتي وفرض الصلاحية والتدقيق
/// داخل الخدمات، والواجهة تعرض الحقيقة فقط (تعطيل/قفل/أدوار/مصفوفة) مع رسائل عربية عند الرفض.
/// غياب الصلاحية ليس فراغاً: رسالة صريحة تشرح السبب ولا تُظهر بيانات — وغياب role.manage
/// يُبلَّغ في قسم المصفوفة وحده حتى تبقى الإدارة المتاحة ظاهرة.
/// </summary>
public sealed partial class UsersRolesViewModel : BaseViewModel
{
    private static readonly Action<ILogger, Exception?> LoadFailedLog =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(1201, "UsersLoadFailed"),
            "Failed to load users/roles administration data");

    private static readonly Action<ILogger, string, Exception?> ActionFailedLog =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1202, "UserAdminActionFailed"),
            "User administration action failed: {Action}");

    private readonly IUserAdminService _users;
    private readonly IRoleAdminService _roleAdmin;
    private readonly ISessionService _session;
    private readonly ILogger<UsersRolesViewModel> _logger;

    /// <summary>كل صلاحيات الكتالوج من آخر قراءة ناجحة — أساس بناء مربعات التحديد.</summary>
    private IReadOnlyList<PermissionOption> _permissionCatalog = [];

    public UsersRolesViewModel(
        IUserAdminService users,
        IRoleAdminService roleAdmin,
        ISessionService session,
        ILogger<UsersRolesViewModel> logger)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _roleAdmin = roleAdmin ?? throw new ArgumentNullException(nameof(roleAdmin));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override string Route => ScreenRoutes.UsersRoles;

    public override string Title => "المستخدمون والصلاحيات";

    public ObservableCollection<UserSummary> Users { get; } = [];

    public ObservableCollection<RoleOption> Roles { get; } = [];

    /// <summary>صفوف الأدوار قابلة للتحديد — تُبنى عند اختيار مستخدم أو عند فتح نموذج الإنشاء.</summary>
    public ObservableCollection<RoleCheckItem> SelectedRoleChecks { get; } = [];

    public ObservableCollection<RoleCheckItem> NewRoleChecks { get; } = [];

    /// <summary>أدوار المصفوفة — من IRoleAdminService (role.manage) لا من قائمة الإسناد.</summary>
    public ObservableCollection<RoleGrants> MatrixRoles { get; } = [];

    /// <summary>مجموعات الصلاحيات مجمّعة حسب الوحدة (البلاغات/الحوادث/…) للعرض في المصفوفة.</summary>
    public ObservableCollection<PermissionGroup> MatrixGroups { get; } = [];

    [ObservableProperty]
    private UserSummary? selectedUser;

    [ObservableProperty]
    private RoleGrants? selectedMatrixRole;

    /// <summary>سبب تعذّر قسم المصفوفة (لا role.manage) — منفصل عن رسالة الشاشة.</summary>
    [ObservableProperty]
    private string matrixBlockedMessage = string.Empty;

    /// <summary>سبب التغيير (اختياري) — يُدوَّن في التدقيق مع قوائم قبل/بعد.</summary>
    [ObservableProperty]
    private string matrixReason = string.Empty;

    [ObservableProperty]
    private string newUsername = string.Empty;

    [ObservableProperty]
    private string newFullName = string.Empty;

    [ObservableProperty]
    private string newPassword = string.Empty;

    [ObservableProperty]
    private string resetPasswordInput = string.Empty;

    partial void OnSelectedMatrixRoleChanged(RoleGrants? value) => RebuildMatrixChecks();

    partial void OnSelectedUserChanged(UserSummary? value)
    {
        SelectedRoleChecks.Clear();
        if (value is null)
        {
            return;
        }

        foreach (var role in Roles)
        {
            SelectedRoleChecks.Add(new RoleCheckItem(
                role.Code, role.NameAr, value.RoleCodes.Contains(role.Code, StringComparer.Ordinal)));
        }
    }

    /// <summary>يحمّل المستخدمين والأدوار — يُستدعى عند فتح الشاشة ويتجاهل إعادة التشغيل أثناء الإنشاء.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = string.Empty;
        StatusMessage = string.Empty;
        SelectedUser = null;
        Users.Clear();
        Roles.Clear();
        SelectedRoleChecks.Clear();
        MatrixRoles.Clear();
        MatrixGroups.Clear();
        SelectedMatrixRole = null;
        MatrixBlockedMessage = string.Empty;

        var actor = _session.Current;
        if (actor is null)
        {
            BlockedMessage = _session.IsDemoMode
                ? "وضع العرض: إدارة المستخدمين متاحة لحساب مصادَق عليه بصلاحية user.manage فقط."
                : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية إدارة المستخدمين.";
            NewRoleChecks.Clear();
            return;
        }

        IsBusy = true;
        try
        {
            var users = await _users.GetUsersAsync(actor.Id);
            var roles = await _users.GetRolesAsync(actor.Id);

            foreach (var user in users)
            {
                Users.Add(user);
            }

            foreach (var role in roles)
            {
                Roles.Add(role);
            }

            RebuildNewRoleChecks();
            BlockedMessage = string.Empty;

            // المصفوفة قراءة ثانية مستقلة بصلاحية role.manage — غيابها رسالة في قسمها لا إسكات الشاشة.
            await LoadMatrixUnsafeAsync(actor.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (Exception ex)
        {
            LoadFailedLog(_logger, ex);
            ErrorMessage = "تعذّر تحميل بيانات المستخدمين — تحقق من الاتصال بقاعدة البيانات وراجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>يحمّل المصفوفة (٥٥ صلاحية × الأدوار) — فقد role.manage يُبلَّغ في قسم المصفوفة فقط.</summary>
    private async Task LoadMatrixUnsafeAsync(Guid actorId)
    {
        try
        {
            var matrix = await _roleAdmin.GetMatrixAsync(actorId);

            _permissionCatalog = matrix.Permissions;
            MatrixRoles.Clear();
            foreach (var role in matrix.Roles)
            {
                MatrixRoles.Add(role);
            }

            SelectedMatrixRole = MatrixRoles.FirstOrDefault(r => r.Code == "sys_admin")
                ?? MatrixRoles.FirstOrDefault();
            MatrixBlockedMessage = string.Empty;
        }
        catch (ForbiddenException ex)
        {
            _permissionCatalog = [];
            MatrixBlockedMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task CreateUserAsync()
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
            var request = new CreateUserRequest(
                NewUsername,
                NewFullName,
                NewPassword,
                NewRoleChecks.Where(c => c.IsChecked).Select(c => c.Code).ToList());

            var created = await _users.CreateUserAsync(actor.Id, request);

            StatusMessage = $"تم إنشاء المستخدم «{created.Username}» وسُجِّل الإجراء في التدقيق.";
            NewUsername = string.Empty;
            NewFullName = string.Empty;
            NewPassword = string.Empty;
            foreach (var check in NewRoleChecks)
            {
                check.IsChecked = false;
            }

            await ReloadKeepBusyAsync();
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // رسالة عربية جاهزة من طبقة النطاق — تُعرض كما هي بلا تفاصيل تقنية.
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "user.create", ex);
            ErrorMessage = "تعذّر إنشاء المستخدم — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveRolesAsync()
    {
        if (SelectedUser is null)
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
            var updated = await _users.SetRolesAsync(
                actor.Id,
                SelectedUser.Id,
                SelectedRoleChecks.Where(c => c.IsChecked).Select(c => c.Code).ToList());

            StatusMessage = $"تم تحديث أدوار «{updated.Username}» وسُجِّل في التدقيق.";
            await ReloadKeepBusyAsync();
            SelectedUser = Users.FirstOrDefault(u => u.Id == updated.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // رسالة عربية جاهزة من طبقة النطاق — تُعرض كما هي بلا تفاصيل تقنية.
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "user.roles_changed", ex);
            ErrorMessage = "تعذّر تحديث الأدوار — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleActiveAsync()
    {
        if (SelectedUser is null)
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
            var target = SelectedUser;
            var updated = await _users.SetActiveAsync(
                actor.Id, target.Id, !target.IsActive, "إجراء من شاشة الإدارة");

            StatusMessage = updated.IsActive
                ? $"تم تفعيل حساب «{updated.Username}» وسُجِّل في التدقيق."
                : $"تم تعطيل حساب «{updated.Username}» وإنهاء جلساته وسُجِّل في التدقيق.";
            await ReloadKeepBusyAsync();
            SelectedUser = Users.FirstOrDefault(u => u.Id == updated.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // رسالة عربية جاهزة من طبقة النطاق — تُعرض كما هي بلا تفاصيل تقنية.
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "user.set_active", ex);
            ErrorMessage = "تعذّر تغيير حالة الحساب — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UnlockAsync()
    {
        if (SelectedUser is null)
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
            var updated = await _users.UnlockAsync(actor.Id, SelectedUser.Id, "فك القفل من شاشة الإدارة");
            StatusMessage = $"فُتح قفل حساب «{updated.Username}» وسُجِّل في التدقيق.";
            await ReloadKeepBusyAsync();
            SelectedUser = Users.FirstOrDefault(u => u.Id == updated.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // رسالة عربية جاهزة من طبقة النطاق — تُعرض كما هي بلا تفاصيل تقنية.
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "user.unlock", ex);
            ErrorMessage = "تعذّر فتح القفل — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ResetPasswordAsync()
    {
        if (SelectedUser is null)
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
            var updated = await _users.ResetPasswordAsync(
                actor.Id, SelectedUser.Id, ResetPasswordInput, "إعادة ضبط من شاشة الإدارة");

            ResetPasswordInput = string.Empty;
            StatusMessage =
                $"أُعيد ضبط كلمة مرور «{updated.Username}» وأُبطلت جلساته القائمة — " +
                "ولا تُسجَّل كلمة المرور في أي سجل.";
            await ReloadKeepBusyAsync();
            SelectedUser = Users.FirstOrDefault(u => u.Id == updated.Id);
        }
        catch (ForbiddenException ex)
        {
            BlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // رسالة عربية جاهزة من طبقة النطاق — تُعرض كما هي بلا تفاصيل تقنية.
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "user.password_reset", ex);
            ErrorMessage = "تعذّر إعادة ضبط كلمة المرور — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveMatrixAsync()
    {
        if (SelectedMatrixRole is null)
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
            var granted = MatrixGroups
                .SelectMany(g => g.Items)
                .Where(c => c.IsChecked)
                .Select(c => c.Code)
                .ToList();

            var roleCode = SelectedMatrixRole.Code;
            var updated = await _roleAdmin.SetRolePermissionsAsync(
                actor.Id, roleCode, granted, MatrixReason);

            MatrixReason = string.Empty;
            StatusMessage = $"حُدِّثت صلاحيات دور «{updated.NameAr}» ({updated.PermissionCodes.Count} صلاحية) " +
                "وقوائم قبل/بعد في التدقيق.";

            var updatedCode = updated.Code;
            await LoadMatrixUnsafeAsync(actor.Id);
            SelectedMatrixRole = MatrixRoles.FirstOrDefault(r => r.Code == updatedCode);
        }
        catch (ForbiddenException ex)
        {
            MatrixBlockedMessage = ex.Message;
        }
        catch (DomainException ex)
        {
            // رسالة عربية جاهزة من طبقة النطاق — تُعرض كما هي (حماية المصفوفة مثلاً).
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ActionFailedLog(_logger, "role.permissions_changed", ex);
            ErrorMessage = "تعذّر حفظ مصفوفة الصلاحيات — راجع سجل الأخطاء.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>يبني مربعات تحديد الدور المختار من الكتالوج — بلا قيم مخترعة.</summary>
    private void RebuildMatrixChecks()
    {
        MatrixGroups.Clear();
        if (SelectedMatrixRole is null || _permissionCatalog.Count == 0)
        {
            return;
        }

        var granted = SelectedMatrixRole.PermissionCodes.ToHashSet(StringComparer.Ordinal);

        foreach (var group in _permissionCatalog
                     .GroupBy(p => p.Module)
                     .OrderBy(g => g.First().Code, StringComparer.Ordinal))
        {
            var permissionGroup = new PermissionGroup(group.Key);
            foreach (var permission in group)
            {
                permissionGroup.Items.Add(new PermissionCheckItem(
                    permission.Code, permission.NameAr, granted.Contains(permission.Code)));
            }

            MatrixGroups.Add(permissionGroup);
        }
    }

    private AuthenticatedUser? RequireActor()
    {
        if (_session.Current is { } actor)
        {
            return actor;
        }

        BlockedMessage = _session.IsDemoMode
            ? "وضع العرض: هذه الإجراءات متاحة لحساب مصادَق عليه بصلاحية user.manage فقط."
            : "لم يُسجَّل الدخول — سجّل الدخول بحساب يملك صلاحية إدارة المستخدمين.";
        return null;
    }

    /// <summary>إعادة تحميل القوائم دون رفع حالة الإنشاء نفسها (كانت مشغولة أصلاً).</summary>
    private async Task ReloadKeepBusyAsync()
    {
        var actor = _session.Current;
        if (actor is null)
        {
            return;
        }

        var users = await _users.GetUsersAsync(actor.Id);
        var roles = await _users.GetRolesAsync(actor.Id);

        Users.Clear();
        foreach (var user in users)
        {
            Users.Add(user);
        }

        Roles.Clear();
        foreach (var role in roles)
        {
            Roles.Add(role);
        }

        RebuildNewRoleChecks();
    }

    private void RebuildNewRoleChecks()
    {
        var previous = NewRoleChecks
            .Where(c => c.IsChecked)
            .Select(c => c.Code)
            .ToHashSet(StringComparer.Ordinal);

        NewRoleChecks.Clear();
        foreach (var role in Roles)
        {
            NewRoleChecks.Add(new RoleCheckItem(role.Code, role.NameAr, previous.Contains(role.Code)));
        }
    }
}

/// <summary>صف دور قابل للتحديد في نموذج الإنشاء أو لوحة أدوار المستخدم المحدّد.</summary>
public sealed partial class RoleCheckItem(string code, string nameAr, bool isChecked) : ObservableObject
{
    public string Code { get; } = code;

    public string NameAr { get; } = nameAr;

    [ObservableProperty]
    private bool isChecked = isChecked;
}

/// <summary>مجموعة صلاحيات بوحدة واحدة (مثال: البلاغات) — عنوان القسم في المصفوفة.</summary>
public sealed class PermissionGroup(string module)
{
    public string Module { get; } = module;

    public ObservableCollection<PermissionCheckItem> Items { get; } = [];
}

/// <summary>مربع تحديد صلاحية واحدة في المصفوفة — الكود والاسم من الكتالوج.</summary>
public sealed partial class PermissionCheckItem(string code, string nameAr, bool isChecked) : ObservableObject
{
    public string Code { get; } = code;

    public string NameAr { get; } = nameAr;

    [ObservableProperty]
    private bool isChecked = isChecked;
}
