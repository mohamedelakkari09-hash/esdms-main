using ECDMS.Infrastructure.Auth;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Data.Seed;

/// <summary>
/// تهيئة أولية آمنة وتُكرَّر دون ضرر (idempotent):
/// - الصلاحيات والأدوار والمصفوفة وقوائم المرجع: تُضاف عند أول تشغيل فقط
///   (ما دون ذلك يُحذَف حذفاً جسماً أو يُعدَّل جدول الأدوار بيد المشغّل).
/// - أدوار/صلاحيات الكتالوج الغائبة تُعاد إضافتها عند كل تشغيل (لا يُدعم حذفها جسماً).
/// - مدير النظام التأسيسي: يُنشأ فقط إن لم يوجد أي مستخدم AND ضُبط اسم/كلمة في
///   إعدادات محلية أو متغيرات بيئة (قرار D-05) — لا توجد كلمة مرور داخل المستودع.
/// </summary>
public static class DbSeeder
{
    public sealed record SeedResult(
        int PermissionsAdded,
        int RolesAdded,
        bool MatrixApplied,
        bool ReferenceDataApplied,
        int IncidentTypesAdded,
        bool TransitionRulesApplied,
        int RiskCriteriaAdded,
        int MunicipalServicesAdded,
        int ExternalOrgsAdded,
        int SettingsAdded,
        bool BootstrapAdminCreated);

    public static async Task<SeedResult> ApplyAsync(
        EcdmsDbContext dbContext,
        string? bootstrapAdminUsername,
        string? bootstrapAdminPassword,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        var now = DateTimeOffset.UtcNow;

        // 1) كتالوج الصلاحيات (إضافة الناقص فقط).
        var existingPermissionCodes = await dbContext.Permissions
            .Select(p => p.Code)
            .ToListAsync(cancellationToken);
        var knownPermissions = existingPermissionCodes.ToHashSet(StringComparer.Ordinal);
        var permissionsAdded = 0;

        foreach (var (code, nameAr) in PermissionCatalog.All)
        {
            if (knownPermissions.Add(code))
            {
                dbContext.Permissions.Add(new PermissionRecord
                {
                    Id = Guid.NewGuid(),
                    Code = code,
                    NameAr = nameAr,
                    CreatedAt = now,
                });
                permissionsAdded++;
            }
        }

        // 2) الأدوار العشرة (إضافة الناقص فقط).
        var existingRoleCodes = await dbContext.Roles
            .Select(r => r.Code)
            .ToListAsync(cancellationToken);
        var knownRoles = existingRoleCodes.ToHashSet(StringComparer.Ordinal);
        var rolesAdded = 0;

        foreach (var (code, nameAr) in RoleCatalog.All)
        {
            if (knownRoles.Add(code))
            {
                dbContext.Roles.Add(new Role
                {
                    Id = Guid.NewGuid(),
                    Code = code,
                    NameAr = nameAr,
                    IsSystem = true,
                    CreatedAt = now,
                });
                rolesAdded++;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // 3) مصفوفة المنح — عند أول تشغيل فقط حتى لا تعارض يد المشغّل على الشاشة.
        var matrixApplied = false;
        if (!await dbContext.RolePermissions.AnyAsync(cancellationToken))
        {
            var roleIds = await dbContext.Roles
                .Where(r => RoleCatalog.All.Select(x => x.Code).Contains(r.Code))
                .ToDictionaryAsync(r => r.Code, r => r.Id, cancellationToken);
            var permissionIds = await dbContext.Permissions
                .ToDictionaryAsync(p => p.Code, p => p.Id, cancellationToken);

            foreach (var (permission, roles) in RolePermissionMatrix.Grants)
            {
                if (!permissionIds.TryGetValue(permission, out var permissionId))
                {
                    continue;
                }

                foreach (var role in roles)
                {
                    if (!roleIds.TryGetValue(role, out var roleId))
                    {
                        continue;
                    }

                    dbContext.RolePermissions.Add(new RolePermissionGrant
                    {
                        RoleId = roleId,
                        PermissionId = permissionId,
                        GrantedAt = now,
                    });
                }
            }

            matrixApplied = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // 4) القوائم المرجعية — عند أول تشغيل فقط (التحرير لاحقاً بيد المشغّل).
        var referenceDataApplied = false;
        if (!await dbContext.ReferenceData.AnyAsync(cancellationToken))
        {
            foreach (var (rtype, code, nameAr) in ReferenceDataSeed.All)
            {
                dbContext.ReferenceData.Add(new ReferenceData
                {
                    Id = Guid.NewGuid(),
                    Rtype = rtype,
                    Code = code,
                    NameAr = nameAr,
                    CreatedAt = now,
                });
            }

            referenceDataApplied = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // 5) أنواع الأزمات ومعايير المخاطر — إضافة الناقص فقط (قوائم قابلة للتحرير).
        var existingTypeCodes = await dbContext.IncidentTypes
            .Select(t => t.Code)
            .ToListAsync(cancellationToken);
        var knownTypeCodes = existingTypeCodes.ToHashSet(StringComparer.Ordinal);
        var incidentTypesAdded = 0;

        foreach (var (code, nameAr, category) in IncidentTypeCatalog.All)
        {
            if (knownTypeCodes.Add(code))
            {
                dbContext.IncidentTypes.Add(new IncidentType
                {
                    Id = Guid.NewGuid(),
                    Code = code,
                    NameAr = nameAr,
                    Category = category,
                    IsActive = true,
                    CreatedAt = now,
                });
                incidentTypesAdded++;
            }
        }

        var existingCriterionCodes = await dbContext.RiskCriteria
            .Select(c => c.Code)
            .ToListAsync(cancellationToken);
        var knownCriterionCodes = existingCriterionCodes.ToHashSet(StringComparer.Ordinal);
        var riskCriteriaAdded = 0;

        foreach (var (code, nameAr, weight, maxScore) in RiskCriterionCatalog.All)
        {
            if (knownCriterionCodes.Add(code))
            {
                dbContext.RiskCriteria.Add(new RiskCriterion
                {
                    Id = Guid.NewGuid(),
                    Code = code,
                    NameAr = nameAr,
                    Weight = weight,
                    MaxScore = maxScore,
                    IsActive = true,
                    CreatedAt = now,
                });
                riskCriteriaAdded++;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        // 6) قواعد الانتقال — عند أول تشغيل فقط (الجدول قابل للتهيئة من الإعدادات لاحقاً).
        //    النطاقان incident وtask يُبذران معاً (المرحلة الرابعة) — subject جزء من الفهرس الفريد.
        var transitionRulesApplied = false;
        if (!await dbContext.StatusTransitionRules.AnyAsync(cancellationToken))
        {
            foreach (var (subject, from, to, permission, requiresReason) in StatusTransitionRuleSeed.All)
            {
                dbContext.StatusTransitionRules.Add(new StatusTransitionRule
                {
                    Id = Guid.NewGuid(),
                    Subject = subject,
                    FromStatus = from,
                    ToStatus = to,
                    RequiredPermission = permission,
                    RequiresReason = requiresReason,
                    IsActive = true,
                    CreatedAt = now,
                });
            }

            transitionRulesApplied = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // 6ب) الخدمات البلدية — إضافة الناقص فقط (جدول مرجعي قابل للتهيئة).
        var existingServiceCodes = await dbContext.MunicipalServices
            .Select(s => s.Code)
            .ToListAsync(cancellationToken);
        var knownServiceCodes = existingServiceCodes.ToHashSet(StringComparer.Ordinal);
        var municipalServicesAdded = 0;

        foreach (var (code, nameAr, category) in MunicipalServiceCatalog.All)
        {
            if (knownServiceCodes.Add(code))
            {
                dbContext.MunicipalServices.Add(new MunicipalService
                {
                    Id = Guid.NewGuid(),
                    Code = code,
                    NameAr = nameAr,
                    Category = category,
                    OwnerKind = ECDMS.Domain.Enums.ResourceOwnerKind.Internal,
                    IsActive = true,
                    CreatedAt = now,
                });
                municipalServicesAdded++;
            }
        }

        if (municipalServicesAdded > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // 6ب2) دليل الجهات الخارجية — إضافة الناقص بالاسم فقط (T-09: لا طلب بجهة غائبة)،
        //      والتحرير لاحقاً من شاشة التنسيق خلف refdata.manage لا ببذر صامت.
        var existingOrgNames = await dbContext.Organizations
            .Where(o => o.Type == OrganizationType.External)
            .Select(o => o.NameAr)
            .ToListAsync(cancellationToken);
        var knownOrgNames = existingOrgNames.ToHashSet(StringComparer.Ordinal);
        var externalOrgsAdded = 0;

        foreach (var (nameAr, contactInfo) in ExternalOrgCatalog.All)
        {
            if (knownOrgNames.Add(nameAr))
            {
                dbContext.Organizations.Add(new Organization
                {
                    Id = Guid.NewGuid(),
                    NameAr = nameAr,
                    Type = OrganizationType.External,
                    ContactInfo = contactInfo,
                    CreatedAt = now,
                });
                externalOrgsAdded++;
            }
        }

        if (externalOrgsAdded > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // 6ج) إعدادات التشغيل — إضافة الناقص فقط (مفتاح فريد؛ تعديل القيم بيد المشغّل
        //     من شاشة الإعدادات مع قيد تدقيق — الافتراضيات من SettingCatalog لا HasData).
        var existingSettingKeys = await dbContext.SystemSettings
            .Select(s => s.Key)
            .ToListAsync(cancellationToken);
        var knownSettingKeys = existingSettingKeys.ToHashSet(StringComparer.Ordinal);
        var settingsAdded = 0;

        foreach (var (key, valueJson, isSensitive, descriptionAr) in SettingCatalog.All)
        {
            if (knownSettingKeys.Add(key))
            {
                dbContext.SystemSettings.Add(new SystemSetting
                {
                    Id = Guid.NewGuid(),
                    Key = key,
                    ValueJson = valueJson,
                    IsSensitive = isSensitive,
                    DescriptionAr = descriptionAr,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
                settingsAdded++;
            }
        }

        if (settingsAdded > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        // 7) مدير النظام التأسيسي — مشروط وبمصدر خارج المستودع فقط.
        var bootstrapAdminCreated = false;
        var username = bootstrapAdminUsername?.Trim().ToLowerInvariant();
        if (bootstrapAdminCreatedBy(username, bootstrapAdminPassword)
            && !await dbContext.Users.AnyAsync(cancellationToken))
        {
            var sysAdminId = await dbContext.Roles
                .Where(r => r.Code == "sys_admin")
                .Select(r => r.Id)
                .FirstOrDefaultAsync(cancellationToken);

            var admin = new User
            {
                Id = Guid.NewGuid(),
                Username = username!,
                FullName = "مسؤول النظام (تأسيسي)",
                PasswordHash = PasswordHasher.Hash(bootstrapAdminPassword!),
                IsActive = true,
                CreatedAt = now,
            };
            dbContext.Users.Add(admin);

            if (sysAdminId != Guid.Empty)
            {
                dbContext.UserRoles.Add(new UserRole
                {
                    UserId = admin.Id,
                    RoleId = sysAdminId,
                    AssignedAt = now,
                });
            }

            dbContext.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                At = now,
                UserId = admin.Id,
                Username = admin.Username,
                Action = "user.bootstrap_created",
                EntityType = "User",
                EntityId = admin.Id.ToString(),
            });

            bootstrapAdminCreated = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new SeedResult(
            permissionsAdded,
            rolesAdded,
            matrixApplied,
            referenceDataApplied,
            incidentTypesAdded,
            transitionRulesApplied,
            riskCriteriaAdded,
            municipalServicesAdded,
            externalOrgsAdded,
            settingsAdded,
            bootstrapAdminCreated);

        static bool bootstrapAdminCreatedBy(string? username, string? password)
            => !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password);
    }
}
