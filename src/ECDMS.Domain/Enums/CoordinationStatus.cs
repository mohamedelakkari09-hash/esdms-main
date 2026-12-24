namespace ECDMS.Domain.Enums;

/// <summary>حالة طلب التنسيق مع جهة خارجية — docs/phase-0/07 (ج5) حرفياً.</summary>
public enum CoordinationStatus
{
    Requested,
    Received,
    Declined,
    Ongoing,
    Closed,
}
