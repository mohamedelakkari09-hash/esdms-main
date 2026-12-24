using ECDMS.Domain.Enums;

namespace ECDMS.Application.Operations;

/// <summary>
/// عقد إدارة الفرق (docs/phase-0/07 ج4 و08): الفرق الفعلية بأعضائها وإتاحتها —
/// الإنشاء والتحرير خلف <c>team.manage</c> وتحديث الإتاحة خلف
/// <c>team.update_availability</c>. لا يُحذف فريق جسدياً (أرشفة فقط R-07).
/// </summary>
public interface ITeamService
{
    /// <summary>كل الفرق غير المؤرشفة مع أعضائها — يتطلب <c>team.view</c>.</summary>
    Task<IReadOnlyList<TeamView>> ListAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>إنشاء فريق بكود فريد (team.manage) — الكود المكرَّر = رفض.</summary>
    Task<TeamView> CreateAsync(
        Guid actorUserId,
        string code,
        string nameAr,
        string? specialty,
        Guid? departmentId,
        CancellationToken cancellationToken = default);

    /// <summary>تعديل بيانات فريق (team.manage): الاسم والتخصص والإدارة.</summary>
    Task<TeamView> UpdateAsync(
        Guid actorUserId,
        Guid teamId,
        string nameAr,
        string? specialty,
        Guid? departmentId,
        CancellationToken cancellationToken = default);

    /// <summary>تحديث الإتاحة (team.update_availability): متاح/مُوجَّه/خارج الخدمة.</summary>
    Task<TeamView> UpdateAvailabilityAsync(
        Guid actorUserId,
        Guid teamId,
        TeamStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>إضافة عضو لفريق (team.manage) — عضوية مكرَّرة في نفس الفريق = رفض.</summary>
    Task<TeamView> AddMemberAsync(
        Guid actorUserId,
        Guid teamId,
        Guid userId,
        string? roleInTeam,
        CancellationToken cancellationToken = default);

    /// <summary>إزالة عضو من فريق (team.manage) — توثيق نهاية الالتحاق لا حذف للأثر.</summary>
    Task<TeamView> RemoveMemberAsync(
        Guid actorUserId,
        Guid teamId,
        Guid userId,
        CancellationToken cancellationToken = default);
}

/// <summary>صورة فريق للعرض — حالته وأعضاؤه بأدوارهم.</summary>
public sealed record TeamView(
    Guid Id,
    string Code,
    string NameAr,
    string? Specialty,
    Guid? DepartmentId,
    TeamStatus Status,
    IReadOnlyList<TeamMemberView> Members);

/// <summary>عضو فريق للعرض — المستخدم ودوره وفترة الالتحاق.</summary>
public sealed record TeamMemberView(
    Guid UserId,
    string Username,
    string FullName,
    string? RoleInTeam,
    DateTimeOffset AssignedFrom,
    DateTimeOffset? AssignedTo);
