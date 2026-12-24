namespace ECDMS.Domain.Common;

/// <summary>استثناء منطقي لأي خرق لقاعدة أعمال داخل النواة. يُترجم في طبقة التطبيق لرسالة عربية.</summary>
public class DomainException : Exception
{
    public DomainException(string message)
        : base(message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
