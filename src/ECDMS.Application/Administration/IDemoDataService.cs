namespace ECDMS.Application.Administration;

/// <summary>نتيجة بذر البيانات التجريبية.</summary>
public sealed record DemoSeedResult(int UsersAdded, int IncidentsAdded, int ReportsAdded, bool AlreadySeeded);

/// <summary>
/// عقد خدمة البيانات التجريبية (الفجوة T-23 في docs/phase-7):
/// بذر وتنظيف السجلات المُعلمة بـ <c>is_demo = true</c> دفعة واحدة، خلف صلاحية <c>demo.seed</c>
/// (مقصورة على sys_admin و ops_manager وفق مصفوفة fase-0/08). لا تُخلط البيانات التجريبية
/// مع البيانات الحقيقية؛ الحذف masse عبر WHERE is_demo = true.
/// </summary>
public interface IDemoDataService
{
    /// <summary>هل توجد بيانات تجريبية في القاعدة حالياً؟ (قراءة خفيفة بلا صلاحية).</summary>
    Task<bool> HasDemoDataAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// يزرع مجموعة تجريبية صغيرة (مستخدم + حادثَان + بلاغان) 모두 IsDemo=true.
    /// متكررة دون ضرر: إن وُجدت بيانات تجريبية تُعيد النتيجة مع AlreadySeeded=true ولا تُضاعِف.
    /// يتطلب <c>demo.seed</c> ويُدوّن الإجراء في سجل التدقيق.
    /// </summary>
    Task<DemoSeedResult> SeedAsync(Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// يُحذف كل السجلات التجريبية (Users/Incidents/IncidentRecords وما يرتبط بها) dove is_demo = true.
    /// يتطلب <c>demo.seed</c> ويُدوّن عدد المحذوفات في سجل التدقيق.
    /// </summary>
    Task<int> PurgeAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}
