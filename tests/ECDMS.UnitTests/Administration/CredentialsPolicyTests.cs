using ECDMS.Application.Administration;
using ECDMS.Domain.Common;
using FluentAssertions;
using Xunit;

namespace ECDMS.UnitTests.Administration;

/// <summary>سياسة بيانات الدخول — قواعد نقية تُختبر بلا قاعدة بيانات.</summary>
public sealed class CredentialsPolicyTests
{
    [Theory]
    [InlineData("Admin.User", "admin.user")]
    [InlineData("  spaced_name  ", "spaced_name")]
    [InlineData("IT-OPERATOR", "it-operator")]
    public void NormalizeUsername_trims_and_lowercases(string input, string expected) =>
        CredentialsPolicy.NormalizeUsername(input).Should().Be(expected);

    [Theory]
    [InlineData("admin")]
    [InlineData("it.bootstrap")]
    [InlineData("a_b-c9")]
    [InlineData("abc")] // الحد الأدنى (3)
    public void Valid_usernames_are_accepted(string username) =>
        CredentialsPolicy.IsValidUsername(CredentialsPolicy.NormalizeUsername(username)).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")] // أقصر من 3
    [InlineData(".starts-with-dot")]
    [InlineData("has space")]
    [InlineData("محمد")]
    public void Invalid_usernames_are_rejected(string? username)
    {
        var normalized = CredentialsPolicy.NormalizeUsername(username);
        CredentialsPolicy.IsValidUsername(normalized).Should().BeFalse();
        var act = () => CredentialsPolicy.EnsureValidUsername(username);
        act.Should().Throw<DomainException>().WithMessage("*اسم المستخدم غير صالح*");
    }

    [Theory]
    [InlineData("Passw0rd123")]
    [InlineData("تميّز2026هنا")]
    [InlineData("aaaaaaaaaa1")]
    public void Valid_passwords_are_accepted(string password) =>
        CredentialsPolicy.IsValidPassword(password).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short1")] // أقصر من 10
    [InlineData("onlylettershere")] // بلا رقم
    [InlineData("1234567890")] // بلا حرف
    [InlineData("Passw0rd123 ")] // مسافة زائدة في الطرف
    // الطول الأقصى مُختبَر في اختبار منفصل بعدّاد محسوب لا بنسختة يدوية.
    public void Invalid_passwords_are_rejected(string? password)
    {
        CredentialsPolicy.IsValidPassword(password).Should().BeFalse();
        var act = () => CredentialsPolicy.EnsureValidPassword(password);
        act.Should().Throw<DomainException>().WithMessage("*كلمة المرور غير صالحة*");
    }

    [Fact]
    public void Password_upper_limit_blocks_oversized_values()
    {
        var oversized = new string('a', CredentialsPolicy.MaxPasswordLength + 1) + "1";

        CredentialsPolicy.IsValidPassword(oversized).Should().BeFalse();
    }

    [Fact]
    public void Username_upper_limit_blocks_oversized_values()
    {
        var oversized = "a" + new string('b', CredentialsPolicy.MaxUsernameLength);

        CredentialsPolicy.IsValidUsername(oversized).Should().BeFalse();
    }
}
