using ECDMS.Contracts.Integration;
using ECDMS.Integrations;
using FluentAssertions;
using Xunit;

namespace ECDMS.IntegrationTests;

/// <summary>
/// بوابة البريد معطّلة في V1 (قرار D-09): استثناء صريح لا فشل صامت ولا إيهام إرسال.
/// </summary>
public sealed class DisabledEmailGatewayTests
{
    [Fact]
    public async Task SendAsync_throws_explicit_integration_exception()
    {
        var gateway = new DisabledEmailGateway();

        Func<Task> act = () => gateway.SendAsync(new EmailMessage(
            To: "ops@example.org",
            Subject: "اختبار",
            Body: "لا يجب أن تُرسل هذه الرسالة إطلاقاً"));

        var exception = await act.Should().ThrowAsync<IntegrationNotAvailableException>();
        exception.Which.Channel.Should().Be("email");
        exception.Which.Message.Should().Contain("not available");
    }

    [Fact]
    public void Reason_documents_decision_D09()
        => DisabledEmailGateway.Reason.Should().Contain("D-09");
}
