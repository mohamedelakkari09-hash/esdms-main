using ECDMS.Application.Identity;
using ECDMS.Application.Incidents;
using ECDMS.Application.Notifications;
using ECDMS.Application.Operations;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using ECDMS.Infrastructure.Incidents;
using ECDMS.Infrastructure.Notifications;
using ECDMS.Infrastructure.Operations;
using FluentAssertions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;
using TaskStatus = ECDMS.Domain.Enums.TaskStatus;

namespace ECDMS.IntegrationTests;

/// <summary>
/// عمليات المرحلة الرابعة على PostgreSQL حقيقي: T-04 (حادث متعدد الأضرار وتقديرات
/// متنوّعة وحماية الضرر المعتمد)، T-06 (مهمة وإسناد لفريق ورفض غير المتاح)،
/// T-07/T-08 (منع التخصيص الزائد والمتزامن بقفل صف)، T-09/T-10 (طلب تنسيق بلا جهة =
/// رفض، ورد على طلب مغلق = رفض)، وT-11 (إغلاق بمهام مفتوحة = رفض برسالة محددة
/// حتى تكتمل المتطلبات).
/// </summary>
[Collection(EcdmsDatabaseTestsGroup.Name)]
public sealed class OperationsLifecycleTests
{
    private readonly EcdmsTestDatabase _database;

    public OperationsLifecycleTests(EcdmsTestDatabase database) => _database = database;

    private TeamService CreateTeamService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private ResourceService CreateResourceService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private TaskService CreateTaskService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext),
        new InAppNotificationChannel(_database.DbContext));

    private DamageService CreateDamageService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private CoordinationService CreateCoordinationService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private IncidentService CreateIncidentService() => new(
        _database.DbContext,
        new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
        new AuditWriter(_database.DbContext));

    private async Task<Guid> AdminIdAsync() =>
        await _database.DbContext.Users
            .Where(u => u.Username == "it.bootstrap")
            .Select(u => u.Id)
            .SingleAsync();

    // ───────────────────────── T-04: حادث متعدد الأضرار ─────────────────────────

    [DatabaseFact]
    public async Task T04_incident_carries_multiple_damages_with_different_estimates()
    {
        var service = CreateDamageService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var first = await service.RecordAsync(
            adminId, incidentId, "أضرار طرق", "انهيار جزء من الرصف أسفل المدرسة", SeverityLevel.High,
            "شارع المدرسة الرئيسي", null, null, DateTimeOffset.UtcNow, null, "فريق سلف", 1500m, "معاينة ميدانية", "إصلاح عاجل");
        var second = await service.RecordAsync(
            adminId, incidentId, "أضرار تصريف", "انسداد ماسورة رئيسية بطول 12 متراً", SeverityLevel.Medium,
            "تقاطع الشارع الشرقي", null, null, DateTimeOffset.UtcNow, null, "فريق صرف", 800m, "عرض سعر", "حفر واستبدال");
        var third = await service.RecordAsync(
            adminId, incidentId, "أضرار إنارة", "سقوط عمود إنارة على الرصيف", SeverityLevel.Low,
            "حديقة المركز", null, null, DateTimeOffset.UtcNow, null, "فريق إنارة", 300m, "جدول مرجعي", "رفع وتركيب");

        first.ReferenceNo.Should().StartWith("DMG-");
        second.ReferenceNo.Should().NotBe(first.ReferenceNo, "أرقام مرجعية فريدة لكل ضرر");
        third.ReferenceNo.Should().NotBe(second.ReferenceNo);

        var list = await service.ListForIncidentAsync(adminId, incidentId);
        list.Should().HaveCount(3, "حادث واحد يحمل ثلاثة أضرار بتقديرات مختلفة (T-04)");
        list.Select(d => d.EstInitialCost).Should().BeEquivalentTo([1500m, 800m, 300m]);
    }

    [DatabaseFact]
    public async Task T04_edit_and_archive_of_cost_approved_damage_are_blocked()
    {
        var service = CreateDamageService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var damage = await service.RecordAsync(
            adminId, incidentId, "أضرار طرق", "كسر في جسر فرعي فوق مجرى الصرف", SeverityLevel.High,
            "المحور الشمالي", null, null, DateTimeOffset.UtcNow, null, null, 5000m, "معاينة", null);

        var approved = await service.ApproveCostAsync(adminId, damage.Id, 5200m, "جدول مرجعي معتمد");
        approved.IsCostApproved.Should().BeTrue();
        approved.EstFinalCost.Should().Be(5200m);

        var edit = async () => await service.UpdateAsync(
            adminId, damage.Id, "نوع آخر", "وصف جديد كافٍ للتعديل الممنوع", SeverityLevel.Low,
            null, null, 100m, null, null, DamageRemediationStatus.Open);
        (await edit.Should().ThrowAsync<DomainException>()).WithMessage("*T-04*");

        var archive = async () => await service.ArchiveAsync(adminId, damage.Id);
        (await archive.Should().ThrowAsync<DomainException>()).WithMessage("*T-04*");

        var remaining = await service.ListForIncidentAsync(adminId, incidentId);
        remaining.Should().HaveCount(1, "الضرر المعتمد يبقى في السجل — لا حذف جسدي (R-07)");
    }

    // ───────────────────────── T-06: مهمة وإسناد ─────────────────────────

    [DatabaseFact]
    public async Task T06_task_created_and_assigned_to_available_team_appears_in_team_list()
    {
        var teams = CreateTeamService();
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var team = await teams.CreateAsync(adminId, $"T-IT-{Guid.NewGuid():N}"[..8], "فريق الإسعاف الميداني", "إسعاف", null);
        var task = await tasks.CreateAsync(
            adminId, incidentId, "تفريغ مياه من المبنى المتهالك", null,
            team.Id, null, TaskPriority.High, DateTimeOffset.UtcNow.AddDays(1), " evacuated and secured");

        task.ReferenceNo.Should().StartWith("TSK-");
        task.Status.Should().Be(TaskStatus.New);

        var assigned = await tasks.AssignAsync(adminId, task.Id, team.Id, null);
        assigned.Status.Should().Be(TaskStatus.Assigned, "الإسناد الأول يقود New → Assigned عبر الجدول النشط");
        assigned.TeamName.Should().Be(team.NameAr);

        var teamTasks = await tasks.ListForTeamAsync(adminId, team.Id);
        teamTasks.Should().ContainSingle(t => t.Id == task.Id, "المهمة تظهر للفريق المكلّف (T-06)");
    }

    [DatabaseFact]
    public async Task T06_assigning_to_off_duty_team_is_rejected_with_specific_message()
    {
        var teams = CreateTeamService();
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var team = await teams.CreateAsync(adminId, $"T-OFF-{Guid.NewGuid():N}"[..8], "فريق خارج الخدمة", null, null);
        await teams.UpdateAvailabilityAsync(adminId, team.Id, TeamStatus.OffDuty);

        var task = await tasks.CreateAsync(
            adminId, incidentId, "إخلاء سكان المنطقة المنخفضة", null, null, null, TaskPriority.Critical, null, null);

        var act = async () => await tasks.AssignAsync(adminId, task.Id, team.Id, null);
        var thrown = await act.Should().ThrowAsync<DomainException>();
        thrown.Which.Message.Should().Contain("خارج الخدمة", "T-06: فريق غير متاح = رفض صريح");
        thrown.Which.Message.Should().Contain(team.NameAr);
    }

    // ───────────────────────── T-07/T-08: تخصيص الموارد ─────────────────────────

    [DatabaseFact]
    public async Task T07_allocation_beyond_available_quantity_is_rejected()
    {
        var resources = CreateResourceService();
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var resource = await resources.ManageAsync(
            adminId, $"VEH-{Guid.NewGuid():N}"[..8], "شاحنة إنقاذ", ResourceKind.Vehicle, 2,
            ResourceOwnerKind.Internal, null);
        var task = await tasks.CreateAsync(
            adminId, incidentId, "نقل معدات الإنقاذ إلى الموقع", null, null, null, TaskPriority.Normal, null, null);

        var allocation = await resources.AllocateAsync(adminId, resource.Id, task.Id, 2);
        allocation.Quantity.Should().Be(2);

        var overAllocate = async () => await resources.AllocateAsync(adminId, resource.Id, task.Id, 1);
        (await overAllocate.Should().ThrowAsync<DomainException>()).WithMessage("*تتجاوز*");

        var refreshed = (await resources.ListAsync(adminId)).Single(r => r.Id == resource.Id);
        refreshed.QuantityAvailable.Should().Be(0, "المتاح صفر بعد استنفاد الرصيد");
    }

    [DatabaseFact]
    public async Task T08_concurrent_allocations_one_succeeds_one_is_rejected()
    {
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        // تخصيصان متزامنان على نفس المورد بكمية تكفي واحداً فقط — سياقان مستقلان (T-08).
        await using var contextA = new EcdmsDbContext(EcdmsDatabase.CreateOptions(_database.ConnectionString));
        await using var contextB = new EcdmsDbContext(EcdmsDatabase.CreateOptions(_database.ConnectionString));

        var resource = new Resource
        {
            Id = Guid.NewGuid(),
            Code = $"CON-{Guid.NewGuid():N}"[..8],
            NameAr = "مولد متنقل للاسعاف",
            Kind = ResourceKind.Equipment,
            QuantityTotal = 1,
            QuantityAvailable = 1,
            OwnerKind = ResourceOwnerKind.Internal,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        contextA.Resources.Add(resource);

        var task = new WorkTask
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"TSK-C{Guid.NewGuid():N}"[..16],
            IncidentId = incidentId,
            Title = "تشغيل المولد في نقطة الإسعاف",
            Status = TaskStatus.New,
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedBy = adminId,
        };
        contextA.Tasks.Add(task);
        await contextA.SaveChangesAsync();

        var serviceA = new ResourceService(
            contextA,
            new PermissionService(contextA, new AuditWriter(contextA)),
            new AuditWriter(contextA));
        var serviceB = new ResourceService(
            contextB,
            new PermissionService(contextB, new AuditWriter(contextB)),
            new AuditWriter(contextB));

        var first = async () => await serviceA.AllocateAsync(adminId, resource.Id, task.Id, 1);
        var second = async () => await serviceB.AllocateAsync(adminId, resource.Id, task.Id, 1);

        // تنفيذ متزامن حقيقي: قفل الصف يمرّر الأسبقية لواحد ثم تقرؤ الأخرى الرصيد المحدّث (T-08).
        async Task<Exception?> RunAsync(Func<Task<ResourceAllocationView>> allocate)
        {
            try
            {
                await allocate();
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        var outcomes = await Task.WhenAll(RunAsync(first), RunAsync(second));

        outcomes.Count(e => e is null).Should().Be(1, "من المتزامنين تنجح واحدة فقط (T-08)");
        var failure = outcomes.Single(e => e is not null);
        failure.Should().BeOfType<DomainException>("الخسارة رفض منطقي برسالة واضحة لا خطأ تقني");
        failure.Message.Should().Contain("تتجاوز");

        await using var verify = new EcdmsDbContext(EcdmsDatabase.CreateOptions(_database.ConnectionString));
        var finalResource = await verify.Resources.SingleAsync(r => r.Id == resource.Id);
        finalResource.QuantityAvailable.Should().Be(0, "لا سالب ولا تخصيص زائد رغم التنافس (T-08)");

        var activeAllocations = await verify.ResourceAllocations
            .CountAsync(a => a.ResourceId == resource.Id && a.ReturnedAt == null);
        activeAllocations.Should().Be(1, "التخصيص الناجح وحده يستمر");
    }

    [DatabaseFact]
    public async Task T08_release_returns_quantity_and_double_release_is_rejected()
    {
        var resources = CreateResourceService();
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var resource = await resources.ManageAsync(
            adminId, $"MAT-{Guid.NewGuid():N}"[..8], "أسمنت", ResourceKind.Material, 100,
            ResourceOwnerKind.Internal, null);
        var task = await tasks.CreateAsync(
            adminId, incidentId, "صبّ قاعدة مضخة الطوارئ", null, null, null, TaskPriority.Normal, null, null);

        var allocation = await resources.AllocateAsync(adminId, resource.Id, task.Id, 40);
        var released = await resources.ReleaseAsync(adminId, allocation.Id);
        released.QuantityAvailable.Should().Be(100, "الاسترجاع يعيد الكمية كاملة للمتاح");

        var doubleRelease = async () => await resources.ReleaseAsync(adminId, allocation.Id);
        (await doubleRelease.Should().ThrowAsync<DomainException>()).WithMessage("*مُرجَع*");
    }

    [DatabaseFact]
    public async Task External_resource_cannot_be_allocated()
    {
        var resources = CreateResourceService();
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var external = await resources.ManageAsync(
            adminId, $"EXT-{Guid.NewGuid():N}"[..8], "رافعة هيدروليكية (مِلك للجهة)", ResourceKind.Equipment, 1,
            ResourceOwnerKind.External, null);
        var task = await tasks.CreateAsync(
            adminId, incidentId, "رفع الحطام من السطح", null, null, null, TaskPriority.High, null, null);

        var act = async () => await resources.AllocateAsync(adminId, external.Id, task.Id, 1);
        (await act.Should().ThrowAsync<DomainException>()).WithMessage("*تنسيق*");
    }

    // ───────────────────────── T-09/T-10: التنسيق مع الجهات ─────────────────────────

    [DatabaseFact]
    public async Task T09_request_without_organization_is_rejected()
    {
        var service = CreateCoordinationService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var act = async () => await service.CreateRequestAsync(
            adminId, Guid.NewGuid(), incidentId, "دعم إغاثة", null);
        (await act.Should().ThrowAsync<DomainException>()).WithMessage("*T-09*");
    }

    [DatabaseFact]
    public async Task T09_request_with_external_org_gets_unique_reference()
    {
        var service = CreateCoordinationService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var org = await CreateExternalOrgAsync("هيئة الدفاع المدني");

        var first = await service.CreateRequestAsync(adminId, org, incidentId, "دعم إطفاء", "خطاب 123");
        var second = await service.CreateRequestAsync(adminId, org, incidentId, "دعم معدات ثقيلة", null);

        first.ReferenceNo.Should().StartWith("EXT-");
        second.ReferenceNo.Should().NotBe(first.ReferenceNo);
        first.Status.Should().Be(CoordinationStatus.Requested);

        var list = await service.ListForIncidentAsync(adminId, incidentId);
        list.Should().HaveCount(2);
    }

    [DatabaseFact]
    public async Task T10_response_is_recorded_and_response_on_closed_request_is_rejected()
    {
        var service = CreateCoordinationService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();
        var org = await CreateExternalOrgAsync("شركة الكهرباء الفرعية");

        var request = await service.CreateRequestAsync(adminId, org, incidentId, "إعادة تغذية خط كهرباء", null);

        var responded = await service.RecordResponseAsync(
            adminId, request.Id, CoordinationStatus.Received, "أرسلت الجهة فريقاً فنياً");
        responded.RespondedAt.Should().NotBeNull("رد الجهة يُوثَّق بوقت الرد (T-10)");
        responded.ResponseNotes.Should().Be("أرسلت الجهة فريقاً فنياً");

        // رد مكرَّر على طلب سجَّل رداً = رفض (T-10).
        var duplicate = async () => await service.RecordResponseAsync(
            adminId, request.Id, CoordinationStatus.Declined, null);
        (await duplicate.Should().ThrowAsync<DomainException>()).WithMessage("*T-10*");

        var closed = await service.CloseAsync(adminId, request.Id, "انتهى التنسيق ووصلت الفرق");
        closed.Status.Should().Be(CoordinationStatus.Closed);

        // رد على طلب مغلق = رفض (T-10).
        var afterClose = async () => await service.RecordResponseAsync(
            adminId, request.Id, CoordinationStatus.Received, null);
        (await afterClose.Should().ThrowAsync<DomainException>()).WithMessage("*T-10*");
    }

    // ─────────────── دليل الجهات: إضافة/تعديل خلف refdata.manage ───────────────

    [DatabaseFact]
    public async Task Directory_org_can_be_created_updated_and_serves_requests()
    {
        var service = CreateCoordinationService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var created = await service.CreateOrganizationAsync(
            adminId, "هيئة الأرصاد الجوية", "مكتب الطوارئ — طرابلس");
        created.NameAr.Should().Be("هيئة الأرصاد الجوية");

        // الجهة الجديدة تصلح لفتح طلب تنسيق مباشرة (الدليل مصدر الطلبات).
        var request = await service.CreateRequestAsync(
            adminId, created.Id, incidentId, "بيانات طقس للمناطق المتضررة", null);
        request.OrgNameAr.Should().Be("هيئة الأرصاد الجوية");

        var updated = await service.UpdateOrganizationAsync(
            adminId, created.Id, "الهيئة العامة للأرصاد", "غرفة العمليات الموحدة");
        updated.NameAr.Should().Be("الهيئة العامة للأرصاد");

        // التعديل يبقى مدوَّناً في التدقيق (قبل/بعد).
        var auditRows = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "liaison.org_updated" && a.EntityId == created.Id.ToString())
            .ToListAsync();
        auditRows.Should().NotBeEmpty("تعديل صف دليل جهة إجراء حساس يُدوَّن (قبل/بعد)");
        var before = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(auditRows[0].Before!);
        var after = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(auditRows[0].After!);
        before.GetProperty("NameAr").GetString().Should().Be("هيئة الأرصاد الجوية");
        after.GetProperty("NameAr").GetString().Should().Be("الهيئة العامة للأرصاد");
    }

    [DatabaseFact]
    public async Task Directory_org_duplicate_name_is_rejected_and_bare_user_is_forbidden()
    {
        var service = CreateCoordinationService();
        var adminId = await AdminIdAsync();

        await service.CreateOrganizationAsync(adminId, "الهلال الأحمر", null);

        var duplicate = async () => await service.CreateOrganizationAsync(adminId, "الهلال الأحمر", null);
        (await duplicate.Should().ThrowAsync<DomainException>())
            .WithMessage("*فريد*", "اسم جهة مكرَّر في الدليل = رفض برسالة محددة");

        // مستخدم بلا صلاحية refdata.manage = ForbiddenException مسجَّل في التدقيق.
        var bareUserId = await CreateBareUserAsync();
        var forbidden = async () => await service.CreateOrganizationAsync(bareUserId, "جهة ممنوعة", null);
        (await forbidden.Should().ThrowAsync<ForbiddenException>())
            .WithMessage("*refdata.manage*");

        var deniedAudits = await _database.DbContext.AuditLogs
            .Where(a => a.Action == "permission.denied" && a.UserId == bareUserId)
            .ToListAsync();
        deniedAudits.Should().NotBeEmpty("محاولة بصلاحية ناقصة تُدوَّن في التدقيق");
    }

    // ───────────────────────── T-11: إغلاق الحادث ومتطلباته ─────────────────────────

    [DatabaseFact]
    public async Task T11_close_with_open_tasks_is_rejected_with_specific_message_then_succeeds_when_complete()
    {
        var incidents = CreateIncidentService();
        var tasks = CreateTaskService();
        var teams = CreateTeamService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var team = await teams.CreateAsync(adminId, $"T-R11-{Guid.NewGuid():N}"[..8], "فريق الاستجابة السريعة", null, null);
        var openTask = await tasks.CreateAsync(
            adminId, incidentId, "تفريغ المياه عن الشارع الرئيسي", null, team.Id, null,
            TaskPriority.High, null, null);
        await tasks.AssignAsync(adminId, openTask.Id, team.Id, null);

        await DriveToAsync(adminId, incidentId, IncidentStatus.AwaitingFinalReview);

        var closeReason = "استُوفيت المتطلبات وانتهت إعادة الخدمات بعد التأكد";
        var blocked = async () => await incidents.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, closeReason, null);
        var thrown = await blocked.Should().ThrowAsync<DomainException>();
        thrown.Which.Message.Should().Contain("مهمة مفتوحة", "T-11: الرفض يعدّ ما بقي برسالة محددة");
        thrown.Which.Message.Should().Contain(openTask.ReferenceNo);

        // إنجاز المهمة بتقرير يفتح الإغلاق الاعتيادي.
        await tasks.TransitionAsync(
            adminId, openTask.Id, TaskStatus.InProgress, null, null);
        await tasks.TransitionAsync(
            adminId, openTask.Id, TaskStatus.Completed, null, "أُنجز التفريغ بالكامل وسُحبت المياه");

        var closed = await incidents.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, closeReason, null);
        closed.Status.Should().Be(IncidentStatus.Closed, "تكمّلت المتطلبات فأُغلق الحادث (T-11)");
    }

    [DatabaseFact]
    public async Task T11_close_with_unrestored_service_is_rejected()
    {
        var incidents = CreateIncidentService();
        var disruptions = new ServiceDisruptionService(
            _database.DbContext,
            new PermissionService(_database.DbContext, new AuditWriter(_database.DbContext)),
            new AuditWriter(_database.DbContext));
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var services = await disruptions.ListServicesAsync(adminId);
        services.Should().NotBeEmpty("البذر يُنشئ الخدمات البلدية الأولية");
        var drainage = services.Single(s => s.Code == "SVC-DRAIN-01");

        await disruptions.RecordAsync(
            adminId, drainage.Id, incidentId, "حي الزهور", "إدارة الصرف", "حفر وإصلاح",
            DateTimeOffset.UtcNow.AddHours(-3));

        await DriveToAsync(adminId, incidentId, IncidentStatus.AwaitingFinalReview);

        var closeReason = "استُوفيت المتطلبات وانتهت إعادة الخدمات بعد التأكد";
        var blocked = async () => await incidents.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, closeReason, null);
        (await blocked.Should().ThrowAsync<DomainException>()).WithMessage("*خدمة متأثرة*");

        // استعادة الخدمة تفتح الإغلاق.
        var active = await disruptions.ListForIncidentAsync(adminId, incidentId);
        var target = active.Single(d => d.Status == ServiceDisruptionStatus.Active);
        await disruptions.RestoreAsync(adminId, target.Id, "عادت الخدمة للعمل");

        var closed = await incidents.TransitionAsync(
            adminId, incidentId, IncidentStatus.Closed, closeReason, null);
        closed.Status.Should().Be(IncidentStatus.Closed);
    }

    // ───────────────────────── قواعد المهام عبر الجدول النشط ─────────────────────────

    [DatabaseFact]
    public async Task Task_invalid_transition_is_rejected_and_completion_requires_report()
    {
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var task = await tasks.CreateAsync(
            adminId, incidentId, "تأمين موقع الحادث بالحواجز", null, null, null, TaskPriority.Normal, null, null);

        // New → Completed غير مسموح جدولياً (R-01).
        var invalid = async () => await tasks.TransitionAsync(
            adminId, task.Id, TaskStatus.Completed, null, "تقرير لا يفيد إذناً بالقفز");
        var thrown = await invalid.Should().ThrowAsync<DomainException>();
        thrown.Which.Message.Should().Contain("غير مسموح");

        // المسار المسموح: New → Assigned → InProgress (جدول القواعد).
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.Assigned, null, null);
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.InProgress, null, null);

        // Completed بدون تقرير إنجاز = رفض (قواعد 04 د).
        var noReport = async () => await tasks.TransitionAsync(
            adminId, task.Id, TaskStatus.Completed, null, null);
        (await noReport.Should().ThrowAsync<DomainException>()).WithMessage("*تقرير إنجاز*");

        var completed = await tasks.TransitionAsync(
            adminId, task.Id, TaskStatus.Completed, null, "وُضعت الحواجز في كامل المحيط");
        completed.Status.Should().Be(TaskStatus.Completed);
        completed.History.Should().HaveCount(3, "كل انتقال سطر جديد في السجل الإضافة-فقط");
        completed.History[0].ToStatus.Should().Be(TaskStatus.Assigned);
        completed.History[1].ToStatus.Should().Be(TaskStatus.InProgress);
        completed.History[2].ToStatus.Should().Be(TaskStatus.Completed);
    }

    [DatabaseFact]
    public async Task Task_cancellation_requires_reason_and_approval_rejection_reopens()
    {
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();

        var task = await tasks.CreateAsync(
            adminId, incidentId, "استطلاع جوي للمنطقة المتضررة", null, null, null, TaskPriority.Normal, null, null);
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.Assigned, null, null);
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.InProgress, null, null);

        // إلغاء بلا سبب = رفض (القاعدة النشطة تلزمه).
        var cancelNoReason = async () => await tasks.TransitionAsync(
            adminId, task.Id, TaskStatus.Cancelled, null, null);
        (await cancelNoReason.Should().ThrowAsync<DomainException>()).WithMessage("*سبب*");

        var cancelled = await tasks.TransitionAsync(
            adminId, task.Id, TaskStatus.Cancelled, "توقف الطائرة للصيانة", null);
        cancelled.Status.Should().Be(TaskStatus.Cancelled);

        // استرجاع قرار الإلغاء بسبب — ثم مسار جديد حتى الإنجاز ورفض الاعتماد يعيد للعمل.
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.New, "عادت الطائرة للخدمة", null);
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.Assigned, null, null);
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.InProgress, null, null);
        await tasks.TransitionAsync(adminId, task.Id, TaskStatus.Completed, null, "تم الاستطلاع وتوثيق المسار");

        var rejected = await tasks.ApproveCompletionAsync(
            adminId, task.Id, approved: false, reason: "الصور غير كاملة — أعد التوثيق");
        rejected.Status.Should().Be(TaskStatus.InProgress, "رفض الاعتماد يعيد المهمة للعمل (04 د)");
        rejected.ApprovedBy.Should().BeNull();
    }

    [DatabaseFact]
    public async Task Task_transitions_without_permission_are_rejected_and_logged()
    {
        var tasks = CreateTaskService();
        var adminId = await AdminIdAsync();
        var incidentId = await CreateIncidentAsync();
        var bareUserId = await CreateBareUserAsync();

        var task = await tasks.CreateAsync(
            adminId, incidentId, "رشّ مطهر في نقاط التجمّع", null, null, null, TaskPriority.Normal, null, null);

        var act = async () => await tasks.TransitionAsync(
            bareUserId, task.Id, TaskStatus.InProgress, null, null);
        var thrown = await act.Should().ThrowAsync<ForbiddenException>();
        thrown.Which.PermissionCode.Should().Be("incident.view",
            "أي مُحوِّل يجب أن يرى المهمة أولاً — الفضفاض هنا أضيق فرصة تجاوز");

        var denialCount = await _database.DbContext.AuditLogs
            .CountAsync(a => a.Action == "permission.denied" && a.UserId == bareUserId);
        denialCount.Should().BeGreaterThan(0, "محاولة الرفض مدوَّنة في التدقيق");
    }

    // ───────────────────────── T-12: استيراد جماعي للمخزون الأولي ─────────────────────────

    [DatabaseFact]
    public async Task T12_bulk_import_resources_from_csv()
    {
        var resources = CreateResourceService();
        var adminId = await AdminIdAsync();
        var csvContent = @"
Code,NameAr,Kind,QuantityTotal,OwnerKind,StorageLocation,AcquisitionDate,UsefulLifeYears,OwningDepartment,IsDedicatedToDisaster,WearCondition
VEH-01,شاحنة إطفاء,Vehicle,15,Internal,Garage,2024-03-15,5,قسم الإطفاء,True,Good
VEH-02,دورية بوليسية,Vehicle,8,Internal,Depot,2023-01-20,7,قسم المرور,False,Good
TEL-01,مجموعة إنقاذ,Equipment,1,Internal,Store,2025-06-10,3,قسم العمليات,True,Fair
";

        var result = await resources.BulkImportAsync(adminId, csvContent, default);

        result.ImportedCount.Should().Be(3, "يجب استيراد 3 أصول بنجاح");
        result.FailedCount.Should().Be(0, "لا يجب أن يفشل أي سطر");
        result.SkippedCount.Should().Be(1, "صف الترويسة يُتجاهل");

        var resource1 = await _database.DbContext.Resources.SingleAsync(r => r.Code == "VEH-01");
        resource1.NameAr.Should().Be("شاحنة إطفاء");
        resource1.Kind.Should().Be(ResourceKind.Vehicle);
        resource1.QuantityTotal.Should().Be(15);
        resource1.QuantityAvailable.Should().Be(15);
        resource1.AcquisitionDate.Should().NotBeNull();
        resource1.AcquisitionDate.Should().Be(DateTimeOffset.Parse("2024-03-15").ToUniversalTime());
        resource1.UsefulLifeYears.Should().Be(5);
        resource1.OwningDepartment.Should().Be("قسم الإطفاء");
        resource1.IsDedicatedToDisaster.Should().BeTrue();
        resource1.WearCondition.Should().Be(ResourceLifeCycleCondition.Good);

        var resource2 = await _database.DbContext.Resources.SingleAsync(r => r.Code == "VEH-02");
        resource2.NameAr.Should().Be("دورية بوليسية");
        resource2.Kind.Should().Be(ResourceKind.Vehicle);
        resource2.QuantityTotal.Should().Be(8);
        resource2.QuantityAvailable.Should().Be(8);

        var resource3 = await _database.DbContext.Resources.SingleAsync(r => r.Code == "TEL-01");
        resource3.NameAr.Should().Be("مجموعة إنقاذ");
        resource3.Kind.Should().Be(ResourceKind.Equipment);
        resource3.QuantityTotal.Should().Be(1);
        resource3.QuantityAvailable.Should().Be(1);
        resource3.IsDedicatedToDisaster.Should().BeTrue();
        resource3.WearCondition.Should().Be(ResourceLifeCycleCondition.Fair);
    }

    // ───────────────────────── helpers ─────────────────────────

    /// <summary>يقود الحادث على المسار الاعتيادي حتى الحالة المستهدفة (قواعد الجدول).</summary>
    private async Task DriveToAsync(Guid actorId, Guid incidentId, IncidentStatus target)
    {
        var service = CreateIncidentService();
        var path = new[]
        {
            IncidentStatus.UnderReview,
            IncidentStatus.Verifying,
            IncidentStatus.Confirmed,
            IncidentStatus.Assessing,
            IncidentStatus.AwaitingApproval,
            IncidentStatus.Responding,
            IncidentStatus.FieldMonitoring,
            IncidentStatus.UnderControl,
            IncidentStatus.Recovering,
            IncidentStatus.AwaitingFinalReview,
            IncidentStatus.Closed,
        };

        var current = IncidentStatus.New;
        foreach (var next in path)
        {
            if (current == target)
            {
                break;
            }

            await service.TransitionAsync(actorId, incidentId, next, null, null);
            current = next;
        }

        current.Should().Be(target);
    }

    private async Task<Guid> CreateIncidentAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            ReferenceNo = $"INC-OPS-{Guid.NewGuid():N}"[..19],
            Title = $"حادث عمليات {Guid.NewGuid():N}",
            Description = "وصف تجريبي كافٍ لاختبارات العمليات — لا يُستخدم في الإنتاج.",
            Severity = SeverityLevel.Medium,
            Status = IncidentStatus.New,
            DiscoveredAt = now,
            CreatedAt = now,
        };

        _database.DbContext.Incidents.Add(incident);
        await _database.DbContext.SaveChangesAsync();
        return incident.Id;
    }

    private async Task<Guid> CreateExternalOrgAsync(string nameAr)
    {
        var org = new Organization
        {
            Id = Guid.NewGuid(),
            NameAr = nameAr,
            Type = OrganizationType.External,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Organizations.Add(org);
        await _database.DbContext.SaveChangesAsync();
        return org.Id;
    }

    private async Task<Guid> CreateBareUserAsync()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "it." + Guid.NewGuid().ToString("N")[..12],
            FullName = "مستخدم بلا صلاحيات عمليات",
            PasswordHash = PasswordHasher.Hash("Bare#Operations2026"),
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        _database.DbContext.Users.Add(user);
        await _database.DbContext.SaveChangesAsync();
        return user.Id;
    }
}
