namespace ECDMS.Domain.Enums;

/// <summary>مِلكية المورد/الخدمة — docs/phase-0/07 (ج4–5): الموارد الخارجية لا تُخصَّص
/// بل يُطلب دعمها فقط عبر التنسيق.</summary>
public enum ResourceOwnerKind
{
    Internal,
    External,
}
