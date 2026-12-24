using System.Text.Json;
using ECDMS.Application.Administration;
using ECDMS.Application.Identity;
using ECDMS.Domain.Common;
using ECDMS.Infrastructure.Data;
using ECDMS.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ECDMS.Infrastructure.Administration;

/// <summary>
/// تنفيذ إعدادات التشغيل خلف <c>settings.manage</c> (docs/phase-0/08 — الإدارة):
/// القراءة تعيد القيم الحساسة مموّهة (لا نصّها في الشاشة)، والتحرير يتحقق أن القيمة
/// JSON صالحة بنفس نوع القيمة الأصلية (رقم/نص/قائمة) ثم يدوّن قبل/بعد في التدقيق.
/// المفاتيح من الكتالوج المزروع؛ مفتاح غير معروف = رفض (لا مفاتيح عامة مفتوحة).
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private const string MaskedValue = "\"••••••\"";

    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public SettingsService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<SettingView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "settings.manage", cancellationToken);

        var rows = await _dbContext.SystemSettings
            .AsNoTracking()
            .OrderBy(s => s.Key)
            .ToListAsync(cancellationToken);

        var usernameById = rows
            .Where(r => r.UpdatedBy is not null)
            .Select(r => r.UpdatedBy!.Value)
            .Distinct()
            .ToDictionary(
                id => id,
                id => _dbContext.Users.Where(u => u.Id == id).Select(u => u.Username).FirstOrDefault());

        return rows
            .Select(r => ToView(r, r.UpdatedBy is { } uid ? usernameById.GetValueOrDefault(uid) : null))
            .ToList();
    }

    public async Task<SettingView> UpdateAsync(
        Guid actorUserId,
        string key,
        string valueJson,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "settings.manage", cancellationToken);

        var normalizedKey = (key ?? string.Empty).Trim();
        var setting = await _dbContext.SystemSettings
            .FirstOrDefaultAsync(s => s.Key == normalizedKey, cancellationToken)
            ?? throw new DomainException(
                $"مفتاح الإعداد «{normalizedKey}» غير معروف — الإعدادات تُدار من الكتالوج المزروع لا بمفاتيح مفتوحة.");

        var normalizedValue = (valueJson ?? string.Empty).Trim();
        if (normalizedValue.Length == 0)
        {
            throw new DomainException("قيمة الإعداد مطلوبة بصيغة JSON (رقم أو نص بين علامتي تنصيص أو قائمة).");
        }

        using var parsed = JsonDocument.Parse(normalizedValue, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
        });
        using var original = JsonDocument.Parse(setting.ValueJson);

        // النوع يجب أن يطابق النوع الأصلي — رقم لا يصبح نصاً والخدمات تقرأه كما هو.
        if (parsed.RootElement.ValueKind != original.RootElement.ValueKind)
        {
            throw new DomainException(
                $"قيمة الإعداد «{setting.Key}» يجب أن يكون نوعها {TypeLabel(original.RootElement.ValueKind)} " +
                $"كالقيمة الحالية ({TypeLabel(parsed.RootElement.ValueKind)} غير مقبول).");
        }

        // القيم المرقمة تُقيَّد بنطاق آمن — الإعدادات تستهلكها خدمات وقت التشغيل.
        if (parsed.RootElement.ValueKind == JsonValueKind.Number)
        {
            var number = parsed.RootElement.GetDouble();
            if (number != Math.Floor(number) || number <= 0)
            {
                throw new DomainException("قيمة إعداد رقمية تكون عددًا موجباً صحيحاً.");
            }
        }

        if (setting.IsSensitive)
        {
            // القيم الحساسة تُحرَّر بلا تدوين قيمتها في التدقيق (متطلب 11).
            await ApplyAsync(actorUserId, setting, normalizedValue, before: null, recordValueInAudit: false, cancellationToken);
            return ToView(setting, await UsernameOfAsync(actorUserId, cancellationToken));
        }

        await ApplyAsync(actorUserId, setting, normalizedValue, before: setting.ValueJson, recordValueInAudit: true, cancellationToken);
        return ToView(setting, await UsernameOfAsync(actorUserId, cancellationToken));
    }

    private async Task ApplyAsync(
        Guid actorUserId,
        SystemSetting setting,
        string valueJson,
        string? before,
        bool recordValueInAudit,
        CancellationToken cancellationToken)
    {
        var auditAfter = recordValueInAudit
            ? JsonSerializer.Serialize(new { setting.Key, ValueJson = valueJson })
            : JsonSerializer.Serialize(new { setting.Key, ValueJson = MaskedValue });

        setting.ValueJson = valueJson;
        setting.UpdatedBy = actorUserId;
        setting.UpdatedAt = DateTimeOffset.UtcNow;

        await _audit.WriteAsync(new AuditEntry(
            "settings.updated",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "SystemSetting",
            setting.Id.ToString(),
            before,
            auditAfter,
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private static SettingView ToView(SystemSetting setting, string? username) =>
        new(
            setting.Key,
            setting.IsSensitive ? MaskedValue : setting.ValueJson,
            setting.IsSensitive,
            setting.DescriptionAr,
            setting.UpdatedBy,
            username,
            setting.UpdatedAt);

    private static string TypeLabel(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Number => "رقم",
        JsonValueKind.String => "نص (بين علامتي تنصيص)",
        JsonValueKind.Array => "قائمة",
        JsonValueKind.True or JsonValueKind.False => "منطقي",
        JsonValueKind.Null => "null",
        _ => kind.ToString(),
    };

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);
}
