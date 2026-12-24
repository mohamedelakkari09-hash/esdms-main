using ECDMS.Domain.Common;
using FluentAssertions;
using Xunit;

namespace ECDMS.UnitTests.Domain;

/// <summary>استثناء النواة يحمل الرسالة والسبب الجذري دون فقد أيهما.</summary>
public sealed class DomainExceptionTests
{
    [Fact]
    public void Carries_message_and_inner_exception()
    {
        var inner = new InvalidOperationException("السبب الجذري");

        var exception = new DomainException("خرق قاعدة أعمال", inner);

        exception.Message.Should().Be("خرق قاعدة أعمال");
        exception.InnerException.Should().BeSameAs(inner);
    }

    [Fact]
    public void Message_only_constructor_works()
    {
        var exception = new DomainException("رسالة");

        exception.Message.Should().Be("رسالة");
        exception.InnerException.Should().BeNull();
    }
}
