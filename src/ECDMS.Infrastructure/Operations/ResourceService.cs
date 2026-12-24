using System.Globalization;
using System.Text;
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
/// تنفيذ إدارة الموارد خلف <c>resource.*</c> (وثائق 07 ج4 وT-07/T-08): التخصيص يخصم
/// من المتاح داخل معاملة بقفل صف (SELECT … FOR UPDATE) — التخصيص الزائد يُرفض، والمتزامنان:
/// واحدة تنجح والثانية تُرفض بعد انتظار القفل بقراءة الرصيد المحدّث (لا قراءة قديمة).
/// المورد الخارجي لا يُخصَّص (يُطلب دعمه عبر التنسيق). الاسترجاع يعيد الكمية ويوثّق الوقت.
/// </summary>
public sealed class ResourceService : IResourceService
{
    private readonly EcdmsDbContext _dbContext;
    private readonly IPermissionService _permissions;
    private readonly IAuditWriter _audit;

    public ResourceService(EcdmsDbContext dbContext, IPermissionService permissions, IAuditWriter audit)
    {
        _dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
    }

    public async Task<IReadOnlyList<ResourceView>> ListAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.view", cancellationToken);

        var resources = await _dbContext.Resources
            .AsNoTracking()
            .Where(r => !r.IsArchived)
            .OrderBy(r => r.Code)
            .ToListAsync(cancellationToken);

        return resources.Select(ToView).ToList();
    }

    public async Task<ResourceView> ManageAsync(
        Guid actorUserId,
        string code,
        string nameAr,
        ResourceKind kind,
        int quantityTotal,
        ResourceOwnerKind ownerKind,
        string? storageLocation,
        CancellationToken cancellationToken = default)
    {
        return await ManageAsync(
            actorUserId, code, nameAr, kind, quantityTotal, ownerKind,
            storageLocation,
            acquisitionDate: null, usefulLifeYears: null,
            owningDepartment: null, isDedicatedToDisaster: null,
            wearCondition: null, cancellationToken);
    }

    public async Task<ResourceView> ManageAsync(
        Guid actorUserId,
        string code,
        string nameAr,
        ResourceKind kind,
        int quantityTotal,
        ResourceOwnerKind ownerKind,
        string? storageLocation,
        DateTimeOffset? acquisitionDate,
        int? usefulLifeYears,
        string? owningDepartment,
        bool? isDedicatedToDisaster,
        ResourceLifeCycleCondition? wearCondition,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.manage", cancellationToken);

        var normalizedCode = (code ?? string.Empty).Trim();
        var normalizedName = (nameAr ?? string.Empty).Trim();

        if (normalizedCode.Length == 0 || normalizedName.Length == 0)
        {
            throw new DomainException("كود المورد واسمها مطلوبان.");
        }

        if (quantityTotal < 0)
        {
            throw new DomainException("الرصيد الإجمالي لا يكون سالباً.");
        }

        var resource = await _dbContext.Resources
            .FirstOrDefaultAsync(
                r => r.Code == normalizedCode && !r.IsArchived, cancellationToken);

        if (resource is null)
        {
            resource = new Resource
            {
                Id = Guid.NewGuid(),
                Code = normalizedCode,
                NameAr = normalizedName,
                Kind = kind,
                OwnerKind = ownerKind,
                StorageLocation = NullIfBlank(storageLocation),
                CreatedAt = DateTimeOffset.UtcNow,
            };
            _dbContext.Resources.Add(resource);
        }

        // V2 المرحلة الأولى: تحديث الحقول الاختيارية عند الاقتضاء (لا تكتب قيم null).
        if (acquisitionDate.HasValue)
            resource.AcquisitionDate = acquisitionDate.Value;
        if (usefulLifeYears.HasValue)
            resource.UsefulLifeYears = usefulLifeYears.Value;
        if (owningDepartment != null)
            resource.OwningDepartment = owningDepartment;
        if (isDedicatedToDisaster.HasValue)
            resource.IsDedicatedToDisaster = isDedicatedToDisaster.Value;
        if (wearCondition.HasValue)
            resource.WearCondition = wearCondition.Value;

        // تعديل الإجمالي لا يتجاوز المتاح الحالي (المحجوز لم يُرجَع) — رصيد سالب مرفوض.
        var newAvailable = quantityTotal - AllocatedQuantityOf(resource.Id);
        if (newAvailable < 0)
        {
            throw new DomainException(
                $"تعذّر تخفيض الإجمالي إلى {quantityTotal}: هناك {AllocatedQuantityOf(resource.Id)} وحدة مخصّصة لم تُرجَع بعد.");
        }

        resource.NameAr = normalizedName;
        resource.Kind = kind;
        resource.OwnerKind = ownerKind;
        resource.StorageLocation = NullIfBlank(storageLocation);
        resource.QuantityTotal = quantityTotal;
        resource.QuantityAvailable = newAvailable;

        // Audit snapshot — قبل وبعد (استثناء الحقول الجديدة V2 من "قبل" للحفاظ على الاستقرار).
        var beforeFields = new
        {
            resource.Code,
            resource.NameAr,
            resource.QuantityTotal,
            resource.QuantityAvailable,
            resource.Kind,
            resource.OwnerKind,
        };
        var afterFields = new
        {
            resource.Code,
            resource.NameAr,
            resource.QuantityTotal,
            resource.QuantityAvailable,
            resource.Kind,
            resource.OwnerKind,
            resource.AcquisitionDate,
            resource.UsefulLifeYears,
            resource.OwningDepartment,
            resource.IsDedicatedToDisaster,
            resource.WearCondition,
        };

        await _audit.WriteAsync(new AuditEntry(
            "resource.saved",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Resource",
            resource.Id.ToString(),
            JsonSerializer.Serialize(beforeFields),
            JsonSerializer.Serialize(afterFields),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);

        return ToView(resource);
    }

    public async Task<ResourceAllocationView> AllocateAsync(
        Guid actorUserId,
        Guid resourceId,
        Guid taskId,
        int quantity,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.allocate", cancellationToken);

        if (quantity <= 0)
        {
            throw new DomainException("كمية التخصيص يجب أن تكون موجبة.");
        }

        var task = await _dbContext.Tasks
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == taskId && !t.IsArchived, cancellationToken)
            ?? throw new DomainException("المهمة غير موجودة أو مؤرشفة.");

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        // قفل صف المورد: المتزامنان ينتظران هنا ثم يقرآن الرصيد بعد حفظ الآخر (T-08).
        var resource = await _dbContext.Resources
            .FromSqlRaw("SELECT * FROM resources WHERE id = {0} FOR UPDATE", resourceId)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("المورد غير موجود أو مؤرشف.");

        if (resource.IsArchived)
        {
            throw new DomainException("المورد المؤرشف لا يُخصَّص.");
        }

        if (resource.OwnerKind == ResourceOwnerKind.External)
        {
            throw new DomainException(
                "المورد الخارجي لا يُخصَّص من المخزون — افتح طلب تنسيق مع الجهة المالكة بدلاً من ذلك.");
        }

        if (resource.QuantityAvailable < quantity)
        {
            throw new DomainException(
                $"الكمية المطلوبة ({quantity}) تتجاوز الرصيد المتاح من «{resource.NameAr}» ({resource.QuantityAvailable}).");
        }

        resource.QuantityAvailable -= quantity;

        var allocation = new ResourceAllocation
        {
            Id = Guid.NewGuid(),
            ResourceId = resource.Id,
            TaskId = task.Id,
            Quantity = quantity,
            AllocatedAt = DateTimeOffset.UtcNow,
            AllocatedBy = actorUserId,
        };
        _dbContext.ResourceAllocations.Add(allocation);

        await _audit.WriteAsync(new AuditEntry(
            "resource.allocated",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Resource",
            resource.Id.ToString(),
            JsonSerializer.Serialize(new { resource.QuantityAvailable, Before = resource.QuantityAvailable + quantity }),
            JsonSerializer.Serialize(new { resource.QuantityAvailable, allocation.Quantity, Task = task.ReferenceNo }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new ResourceAllocationView(
            allocation.Id,
            resource.Id,
            resource.Code,
            resource.NameAr,
            task.Id,
            allocation.Quantity,
            allocation.AllocatedAt,
            false);
    }

    public async Task<ResourceView> ReleaseAsync(
        Guid actorUserId,
        Guid allocationId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.release", cancellationToken);

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var allocation = await _dbContext.ResourceAllocations
            .Include(a => a.Resource)
            .FirstOrDefaultAsync(a => a.Id == allocationId, cancellationToken)
            ?? throw new DomainException("التخصيص غير موجود.");

        if (allocation.ReturnedAt is not null)
        {
            throw new DomainException("هذا التخصيص مُرجَع مسبقاً — الاسترجاع المكرَّر مرفوض.");
        }

        // قفل صف المورد قبل إرجاع الرصيد (نفس تسلسل التخصيص).
        await _dbContext.Resources
            .FromSqlRaw("SELECT * FROM resources WHERE id = {0} FOR UPDATE", allocation.ResourceId)
            .FirstOrDefaultAsync(cancellationToken);

        allocation.ReturnedAt = DateTimeOffset.UtcNow;
        allocation.ReturnedBy = actorUserId;
        allocation.Resource.QuantityAvailable = Math.Min(
            allocation.Resource.QuantityAvailable + allocation.Quantity,
            allocation.Resource.QuantityTotal);

        await _audit.WriteAsync(new AuditEntry(
            "resource.released",
            actorUserId,
            await UsernameOfAsync(actorUserId, cancellationToken),
            "Resource",
            allocation.ResourceId.ToString(),
            JsonSerializer.Serialize(new { allocation.Quantity }),
            JsonSerializer.Serialize(new { allocation.Resource.QuantityAvailable }),
            null),
            cancellationToken);

        await _dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return ToView(allocation.Resource);
    }

    public async Task<IReadOnlyList<ResourceAllocationView>> ListForResourceAsync(
        Guid actorUserId,
        Guid resourceId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.view", cancellationToken);

        var allocations = await _dbContext.ResourceAllocations
            .AsNoTracking()
            .Include(a => a.Resource)
            .Where(a => a.ResourceId == resourceId)
            .OrderByDescending(a => a.ReturnedAt == null)
            .ThenByDescending(a => a.AllocatedAt)
            .ToListAsync(cancellationToken);

        return allocations.Select(a => new ResourceAllocationView(
            a.Id,
            a.ResourceId,
            a.Resource.Code,
            a.Resource.NameAr,
            a.TaskId,
            a.Quantity,
            a.AllocatedAt,
            a.ReturnedAt is not null)).ToList();
    }

    public async Task<IReadOnlyList<ResourceAllocationView>> ListForTaskAsync(
        Guid actorUserId,
        Guid taskId,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.view", cancellationToken);

        var allocations = await _dbContext.ResourceAllocations
            .AsNoTracking()
            .Include(a => a.Resource)
            .Where(a => a.TaskId == taskId)
            .OrderByDescending(a => a.ReturnedAt == null)
            .ThenByDescending(a => a.AllocatedAt)
            .ToListAsync(cancellationToken);

        return allocations.Select(a => new ResourceAllocationView(
            a.Id,
            a.ResourceId,
            a.Resource.Code,
            a.Resource.NameAr,
            a.TaskId,
            a.Quantity,
            a.AllocatedAt,
            a.ReturnedAt is not null)).ToList();
    }

    /// <summary>
    /// استيراد جماعي للمخزون الأولي من CSV (V2 المرحلة الأولى) — يُدخل كل صف بتنسيق:
    /// <c>Code, NameAr, Kind, QuantityTotal, OwnerKind, StorageLocation, AcquisitionDate,
    /// UsefulLifeYears, OwningDepartment, IsDedicatedToDisaster, WearCondition</c>.
    /// </summary>
    public async Task<ResourceBulkImportResult> BulkImportAsync(
        Guid actorUserId,
        string csvContent,
        CancellationToken cancellationToken = default)
    {
        await _permissions.EnsureAsync(actorUserId, "resource.manage", cancellationToken);

        if (string.IsNullOrWhiteSpace(csvContent))
        {
            throw new DomainException("محتوى CSV فارغ.");
        }

        var rows = ParseCsvRows(csvContent, out var skippedCount);
        var importedCount = 0;
        var failedCount = 0;
        var errors = new List<string>();

        // تحليل الصفوف أولاً (لا كلمة واحدة) — الصفوف المعطوبة تُسجَّل أخطاؤها وتبقى بقية الدفعة.
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var importRows = new List<ResourceImportRow>();

        for (var i = 0; i < rows.Count; i++)
        {
            var lineNo = i + 1;
            var line = rows[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var row = ParseResourceRow(line, lineNo);
                if (!seenCodes.Add(row.Code))
                {
                    throw new DomainException($"كود مستحدث مسبقاً في الدفعة: {row.Code}");
                }
                importRows.Add(row);
            }
            catch (Exception ex) when (ex is DomainException or FormatException or ArgumentException or OverflowException)
            {
                failedCount++;
                errors.Add($"السطر {lineNo}: {ex.Message}");
            }
        }

        // الاستيراد: upsert لكل صف صالح — صفوف التخصيص غير المُرجَع تُرفض دون إسقاط البقية.
        var importedCodes = new List<string>();
        foreach (var row in importRows)
        {
            var resource = await _dbContext.Resources
                .FirstOrDefaultAsync(
                    r => r.Code == row.Code && !r.IsArchived, cancellationToken);

            int allocated = 0;
            if (resource is not null)
            {
                allocated = AllocatedQuantityOf(resource.Id);
                if (row.QuantityTotal < allocated)
                {
                    failedCount++;
                    errors.Add(
                        $"الكود {row.Code}: تعذّر تخفيض الإجمالي إلى {row.QuantityTotal} — هناك {allocated} وحدة مخصّصة لم تُرجَع بعد.");
                    continue;
                }

                resource.NameAr = row.NameAr;
                resource.Kind = row.Kind;
                resource.OwnerKind = row.OwnerKind;
                resource.StorageLocation = row.StorageLocation;
                resource.QuantityTotal = row.QuantityTotal;
                resource.QuantityAvailable = row.QuantityTotal - allocated;
                resource.AcquisitionDate = row.AcquisitionDate;
                resource.UsefulLifeYears = row.UsefulLifeYears;
                resource.OwningDepartment = row.OwningDepartment;
                resource.IsDedicatedToDisaster = row.IsDedicatedToDisaster;
                resource.WearCondition = row.WearCondition;
            }
            else
            {
                resource = new Resource
                {
                    Id = Guid.NewGuid(),
                    Code = row.Code,
                    NameAr = row.NameAr,
                    Kind = row.Kind,
                    QuantityTotal = row.QuantityTotal,
                    QuantityAvailable = row.QuantityTotal,
                    OwnerKind = row.OwnerKind,
                    StorageLocation = row.StorageLocation,
                    CreatedAt = DateTimeOffset.UtcNow,
                    AcquisitionDate = row.AcquisitionDate,
                    UsefulLifeYears = row.UsefulLifeYears,
                    OwningDepartment = row.OwningDepartment,
                    IsDedicatedToDisaster = row.IsDedicatedToDisaster,
                    WearCondition = row.WearCondition,
                };
                _dbContext.Resources.Add(resource);
            }

            importedCodes.Add(resource.Code);
            importedCount++;
        }

        if (importedCount > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);

            await _audit.WriteAsync(new AuditEntry(
                "resource.bulk_imported",
                actorUserId,
                await UsernameOfAsync(actorUserId, cancellationToken),
                "Resource",
                "bulk-import",
                JsonSerializer.Serialize(new { importedCount, failedCount, skippedCount }),
                JsonSerializer.Serialize(new
                {
                    importedCount,
                    failedCount,
                    skippedCount,
                    codes = importedCodes,
                    errors = errors.Count <= 20 ? errors : errors.Take(20).ToList(),
                }),
                null),
                cancellationToken);
        }

        return new ResourceBulkImportResult(importedCount, skippedCount, failedCount, errors);
    }

    /// <summary>يقسّم المحتوى إلى أسطر غير معدّلة — يحترم الاقتباس المرن (CSV بسيط).</summary>
    private static List<string> ParseCsvRows(string csvContent, out int skippedCount)
    {
        skippedCount = 0;
        var lines = csvContent.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
        var rows = new List<string>();
        var firstDataRow = true;

        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            // أول صف: إذا كان يشبه الترويسة (مثل "Code, NameAr, ...") تُتجاهل.
            if (firstDataRow)
            {
                firstDataRow = false;
                var cells = SplitCsvLine(raw);
                if (cells.Count > 0 && (string.Equals(cells[0], "Code", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(cells[0], "الكود", StringComparison.Ordinal)
                    || cells[0].Trim() == "code"))
                {
                    skippedCount++;
                    continue;
                }
            }

            rows.Add(raw);
        }

        return rows;
    }

    /// <summary>يقرأ السطر إلى <see cref="ResourceImportRow"/> باستخدام الأعمدة المذكورة.</summary>
    private static ResourceImportRow ParseResourceRow(string line, int lineNo)
    {
        var cells = SplitCsvLine(line);
        const int Expected = 11;

        if (cells.Count < Expected)
        {
            throw new DomainException($"السطر {lineNo}: يتوقع {Expected} أعمدة ووُجدت {cells.Count}");
        }

        var code = cells[0].Trim();
        var nameAr = cells[1].Trim();
        if (code.Length == 0 || nameAr.Length == 0)
        {
            throw new DomainException($"السطر {lineNo}: الكود واسم المورد مطلوبان");
        }

        var kind = ParseEnumValue<ResourceKind>(cells[2], lineNo, "النوع") ?? throw new DomainException($"السطر {lineNo}: النوع مطلوب");
        var quantityTotal = int.Parse(cells[3].Trim(), CultureInfo.InvariantCulture);
        if (quantityTotal < 0)
        {
            throw new DomainException($"السطر {lineNo}: الكمية الإجمالية لا يمكن أن تكون سالباً");
        }

        var ownerKind = ParseEnumValue<ResourceOwnerKind>(cells[4], lineNo, "الملكية") ?? ResourceOwnerKind.Internal;

        var storageLocation = cells[5].Trim();
        if (storageLocation.Length == 0)
            storageLocation = null;

        DateTimeOffset? acquisitionDate = null;
        if (cells[6].Trim().Length > 0)
        {
            // يُفضَّل UTC لأن PostgreSQL يسمح بـ timestamptz فقط عند offset 0.
            acquisitionDate = DateTimeOffset.Parse(cells[6].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToUniversalTime();
        }

        int? usefulLifeYears = null;
        if (cells[7].Trim().Length > 0)
        {
            usefulLifeYears = int.Parse(cells[7].Trim(), CultureInfo.InvariantCulture);
        }

        var owningDepartment = cells[8].Trim();
        if (owningDepartment.Length == 0)
            owningDepartment = null;

        var isDedicatedToDisaster = ParseBool(cells[9], lineNo, "IsDedicatedToDisaster");

        var wearCondition = ParseEnumValue<ResourceLifeCycleCondition>(cells[10], lineNo, "حالة التآكل") ?? ResourceLifeCycleCondition.Good;

        return new ResourceImportRow(
            code,
            nameAr,
            kind,
            quantityTotal,
            ownerKind,
            storageLocation,
            acquisitionDate,
            usefulLifeYears,
            owningDepartment,
            isDedicatedToDisaster,
            wearCondition);
    }

    private static T? ParseEnumValue<T>(string value, int lineNo, string fieldName)
        where T : struct, Enum
    {
        var normalized = value.Trim();

        if (Enum.TryParse<T>(normalized, true, out var result))
        {
            return result;
        }

        // أسماء عربية بديلة — تحويل حسب نوع التعداد.
        if (typeof(T) == typeof(ResourceKind))
        {
            return normalized switch
            {
                "مركبة" => (T?)(object)ResourceKind.Vehicle,
                "أداة" => (T?)(object)ResourceKind.Tool,
                "مادة" => (T?)(object)ResourceKind.Material,
                "معدة" or "معده" => (T?)(object)ResourceKind.Equipment,
                _ => null,
            };
        }

        if (typeof(T) == typeof(ResourceOwnerKind))
        {
            return normalized switch
            {
                "داخلي" => (T?)(object)ResourceOwnerKind.Internal,
                "خارجي" => (T?)(object)ResourceOwnerKind.External,
                _ => null,
            };
        }

        if (typeof(T) == typeof(ResourceLifeCycleCondition))
        {
            return normalized switch
            {
                "ممتاز" => (T?)(object)ResourceLifeCycleCondition.Excellent,
                "جيد" => (T?)(object)ResourceLifeCycleCondition.Good,
                "مقبول" => (T?)(object)ResourceLifeCycleCondition.Fair,
                "سيئ" => (T?)(object)ResourceLifeCycleCondition.Poor,
                "خارج الخدمة" => (T?)(object)ResourceLifeCycleCondition.OutOfService,
                _ => null,
            };
        }

        throw new DomainException($"السطر {lineNo}: قيمة {fieldName} غير صالحة: {value}");
    }

    private static bool ParseBool(string value, int lineNo, string fieldName)
    {
        var normalized = value.Trim();
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        if (string.Equals(normalized, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "1", StringComparison.Ordinal)
            || string.Equals(normalized, "yes", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "نعم", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(normalized, "false", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "0", StringComparison.Ordinal)
            || string.Equals(normalized, "no", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "لا", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new DomainException($"السطر {lineNo}: قيمة غير صالحة لـ {fieldName}: {value}");
    }

    /// <summary>يطابق القيم مع المسافات الزائدة وإعادة التنسيق — يسقط القائمة الفارغة.</summary>
    private static List<string> SplitCsvLine(string line)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        cells.Add(current.ToString());
        return cells.Select(c => c.Trim()).ToList();
    }

    /// <summary>مجموع الكميات المخصّصة غير المُرجَعة — يُحسب داخل معاملة التعديل.</summary>
    private int AllocatedQuantityOf(Guid resourceId) =>
        _dbContext.ResourceAllocations
            .Where(a => a.ResourceId == resourceId && a.ReturnedAt == null)
            .Sum(a => a.Quantity);

    private async Task<string?> UsernameOfAsync(Guid actorUserId, CancellationToken cancellationToken) =>
        await _dbContext.Users
            .Where(u => u.Id == actorUserId)
            .Select(u => u.Username)
            .FirstOrDefaultAsync(cancellationToken);

    private static ResourceView ToView(Resource resource) =>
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

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
