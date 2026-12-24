namespace ECDMS.Domain.Enums;

/// <summary>حالة انقطاع الخدمة المتأثرة — نشطة حتى الاستعادة (restored_at يُملأ عند الإغلاق).</summary>
public enum ServiceDisruptionStatus
{
    Active,
    Restored,
}
