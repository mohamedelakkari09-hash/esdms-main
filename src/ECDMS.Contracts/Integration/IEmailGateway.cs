namespace ECDMS.Contracts.Integration;

/// <summary>
/// عقد بوابة البريد — كل قناة خارجية خلف واجهة مستقلة حتى لا تؤثر أعطالها على الوظائف الأساسية
/// (docs/phase-0/03-architecture.md، بند 14 من المتطلبات).
/// </summary>
public interface IEmailGateway
{
    /// <summary>يُرسل رسالة عبر القناة المهيأة، أو يرمي <see cref="IntegrationNotAvailableException"/> إن لم تُهيأ.</summary>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
