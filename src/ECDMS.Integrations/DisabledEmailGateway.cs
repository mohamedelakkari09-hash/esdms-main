using ECDMS.Contracts.Integration;

namespace ECDMS.Integrations;

/// <summary>
/// بوابة بريد معطّلة في V1 — لا إرسال خارجي قبل اعتماد مزود وصلاحيات (قرار D-09).
/// ترمي استثناءً صريحاً بدل الإيهام بالإرسال الناجح أو الفشل الصامت.
/// </summary>
public sealed class DisabledEmailGateway : IEmailGateway
{
    public const string Reason = "Out of V1 scope (decision D-09): use in-app notifications until a provider is approved.";

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        => throw new IntegrationNotAvailableException("email", Reason);
}
