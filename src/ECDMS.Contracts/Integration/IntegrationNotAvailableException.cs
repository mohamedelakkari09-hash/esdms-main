namespace ECDMS.Contracts.Integration;

/// <summary>يعني: التكامل الخارجي غير مهيأ في هذه النسخة أو تعذّر الوصول إليه — لا يُعرض للمستخدم كخطأ تقني.</summary>
public class IntegrationNotAvailableException : Exception
{
    public IntegrationNotAvailableException(string channel, string reason)
        : base($"Integration '{channel}' is not available: {reason}")
    {
        Channel = channel;
    }

    public string Channel { get; }
}
