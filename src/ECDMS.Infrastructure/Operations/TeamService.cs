using System.Text.Json;
using ECDMS.Application.Identity;
using ECDMS.Application.Operations;
using ECDMS.Domain.Common;
using ECDMS.Domain.Enums;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Operations;

/// <summary>
/// تنفيذ إدارة الفرق خلف <c>team.*</c> (وثائق 07 ج4 و08): كود فريد، أعضاء بدور
/// وفترة ارتباط، وإتاحة تُحدَّث وتُدوَّن في التدقيق — لا حذف جسدي (أرشفة R-07).
/// </summary>
public sealed class TeamService : ITeamService
{
    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public TeamService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<TeamView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.view", cancellationToken);

        var teams = await _dbContext.Teams
            .AsNoTracking()
            .Include(t => t.Members)
            .ThenInclude(m => m.User)
            .Where(t => !t.IsArchived)
            .OrderBy(t => t.Code)
            .ToListAsync(cancellationToken);

        return teams.Select(ToView).ToList();
    }

    public async Task<TeamView> CreateAsync(
        Guid actorUserId,
        string code,
        string nameAr,
        string? specialty,
        Guid? departmentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.manage", cancellationToken);

        var normalizedCode = (code ?? string.Empty).Trim();
        var normalizedName = (nameAr ?? string.Empty).Trim();

        if (normalizedCode.Length == 0 || normalizedName.Length == 0)
        {
            throw new DomainException("كود الفريق واسمها مطلوبان.");
        }

        if (await _dbContext.Teams.AnyAsync(
                t => t.Code == normalizedCode && !t.IsArchived, cancellationToken))
        {
            throw new DomainException($"كود الفريق «{normalizedCode}» مستخدم مسبقاً — الكود فريد.");
        }

        if (departmentId is { } department && !await _dbContext.Departments.AnyAsync(
                d => d.Id == department, cancellationToken))
        {
            throw new DomainException("الإدارة المحددة غير موجودة.");
        }

        var team = new Team
        {
            Id = Guid.NewGuid(),
            Code = normalizedCode,
            NameAr = normalizedName,
            Specialty = NullIfBlank(specialty),
            DepartmentId = departmentId,
            Status = TeamStatus.Available,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        _dbContext.Teams.Add(team);

        await _audit.WriteAsync(new AuditEntry(
            "team.created",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Team",
            team.Id.ToString(),
            null,
            JsonSerializer.Serialize(new { team.Code, team.NameAr }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(team);
    }

    public async Task<TeamView> UpdateAsync(
        Guid actorUserId,
        Guid teamId,
        string nameAr,
        string? specialty,
        Guid? departmentId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.manage", cancellationToken);

        var team = await FindAsync(teamId, cancellationToken);
        var normalizedName = (nameAr ?? string.Empty).Trim();
        if (normalizedName.Length == 0)
        {
            throw new DomainException("اسم الفريق مطلوب.");
        }

        if (departmentId is { } department && !await _dbContext.Departments.AnyAsync(
                d => d.Id == department, cancellationToken))
        {
            throw new DomainException("الإدارة المحددة غير موجودة.");
        }

        var before = JsonSerializer.Serialize(new { team.NameAr, team.Specialty, team.DepartmentId });
        team.NameAr = normalizedName;
        team.Specialty = NullIfBlank(specialty);
        team.DepartmentId = departmentId;

        await _audit.WriteAsync(new AuditEntry(
            "team.updated",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Team",
            team.Id.ToString(),
            before,
            JsonSerializer.Serialize(new { team.NameAr, team.Specialty, team.DepartmentId }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(team.Id, cancellationToken);
    }

    public async Task<TeamView> UpdateAvailabilityAsync(
        Guid actorUserId,
        Guid teamId,
        TeamStatus status,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.update_availability", cancellationToken);

        var team = await FindAsync(teamId, cancellationToken);
        var before = team.Status;
        team.Status = status;

        await _audit.WriteAsync(new AuditEntry(
            "team.availability_changed",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Team",
            team.Id.ToString(),
            JsonSerializer.Serialize(new { Status = before.ToString() }),
            JsonSerializer.Serialize(new { Status = status.ToString() }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(team.Id, cancellationToken);
    }

    public async Task<TeamView> AddMemberAsync(
        Guid actorUserId,
        Guid teamId,
        Guid userId,
        string? roleInTeam,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.manage", cancellationToken);

        var team = await FindAsync(teamId, cancellationToken);

        var user = await _dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new DomainException("المستخدم المحدد غير موجود.");

        var alreadyMember = await _dbContext.TeamMembers.AnyAsync(
            m => m.TeamId == team.Id && m.UserId == userId && m.AssignedTo == null,
            cancellationToken);
        if (alreadyMember)
        {
            throw new DomainException("هذا المستخدم عضو فاعل في الفريق مسبقاً — العضوية المكرَّرة مرفوضة.");
        }

        _dbContext.TeamMembers.Add(new TeamMember
        {
            Id = Guid.NewGuid(),
            TeamId = team.Id,
            UserId = userId,
            RoleInTeam = NullIfBlank(roleInTeam),
            AssignedFrom = DateTimeOffset.UtcNow,
        });

        await _audit.WriteAsync(new AuditEntry(
            "team.member_added",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Team",
            team.Id.ToString(),
            null,
            JsonSerializer.Serialize(new { user.Username, RoleInTeam = NullIfBlank(roleInTeam) }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(team.Id, cancellationToken);
    }

    public async Task<TeamView> RemoveMemberAsync(
        Guid actorUserId,
        Guid teamId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "team.manage", cancellationToken);

        var team = await FindAsync(teamId, cancellationToken);

        var member = await _dbContext.TeamMembers
            .FirstOrDefaultAsync(
                m => m.TeamId == team.Id && m.UserId == userId && m.AssignedTo == null,
                cancellationToken)
            ?? throw new DomainException("العضو غير موجود في هذا الفريق.");

        // توثيق نهاية الالتحاق لا حذف للأثر.
        member.AssignedTo = DateTimeOffset.UtcNow;

        await _audit.WriteAsync(new AuditEntry(
            "team.member_removed",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Team",
            team.Id.ToString(),
            JsonSerializer.Serialize(new { member.UserId }),
            null,
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return await ReloadAsync(team.Id, cancellationToken);
    }

    private async Task<Team> FindAsync(Guid teamId, CancellationToken cancellationToken) =>
        await _dbContext.Teams
            .Include(t => t.Members)
            .ThenInclude(m => m.User)
            .FirstOrDefaultAsync(t => t.Id == teamId && !t.IsArchived, cancellationToken)
        ?? throw new DomainException("الفريق غير موجود أو مؤرشف.");

    private async Task<TeamView> ReloadAsync(Guid teamId, CancellationToken cancellationToken)
    {
        var team = await _dbContext.Teams
            .AsNoTracking()
            .Include(t => t.Members)
            .ThenInclude(m => m.User)
            .FirstOrDefaultAsync(t => t.Id == teamId, cancellationToken)
            ?? throw new DomainException("الفريق غير موجود أو مؤرشف.");

        return ToView(team);
    }

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static TeamView ToView(Team team) =>
        new(
            team.Id,
            team.Code,
            team.NameAr,
            team.Specialty,
            team.DepartmentId,
            team.Status,
            team.Members
                .Where(m => m.AssignedTo == null)
                .OrderBy(m => m.User.Username)
                .Select(m => new TeamMemberView(
                    m.UserId,
                    m.User.Username,
                    m.User.FullName,
                    m.RoleInTeam,
                    m.AssignedFrom,
                    m.AssignedTo))
                .ToList());

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
