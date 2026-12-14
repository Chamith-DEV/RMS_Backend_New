using RMS.Application.Services;

namespace RMS.Tests.Security;

// The rules that exist today: required, 8 to 72 characters, not the username, not on the common-password list.
// (There is no upper-case/digit/symbol rule.)
public class PasswordPolicyTests
{
    [Fact]
    public void Validate_NullOrEmpty_SaysPasswordIsRequired()
    {
        Assert.Equal("Password is required.", PasswordPolicy.Validate(null, "waiter"));
        Assert.Equal("Password is required.", PasswordPolicy.Validate("", "waiter"));
    }

    [Fact]
    public void Validate_SevenCharacters_IsTooShortButEightIsAccepted()
    {
        Assert.Contains("at least 8", PasswordPolicy.Validate("Kd7#xQ2", "waiter"));
        Assert.Null(PasswordPolicy.Validate("Kd7#xQ2m", "waiter"));
    }

    [Fact]
    public void Validate_SeventyThreeCharacters_IsTooLongButSeventyTwoIsAccepted()
    {
        Assert.Contains("at most 72", PasswordPolicy.Validate(new string('k', 73), "waiter"));
        Assert.Null(PasswordPolicy.Validate(new string('k', 72), "waiter"));
    }

    [Fact]
    public void Validate_PasswordEqualToUsernameIgnoringCase_IsRejected()
    {
        Assert.Contains("different from the username", PasswordPolicy.Validate("Cashier-User", "cashier-user"));
    }

    [Fact]
    public void Validate_CommonPasswordInAnyCase_IsRejected()
    {
        foreach (var password in new[] { "password123", "PASSWORD123", "Qwerty123", "changeme" })
            Assert.Contains("too common", PasswordPolicy.Validate(password, "someone"));
    }

    [Fact]
    public void Validate_RejectionMessages_NeverContainThePassword()
    {
        foreach (var attempt in new[] { "short", "Cashier-User", "password123", new string('z', 80) })
        {
            var message = PasswordPolicy.Validate(attempt, "cashier-user");
            Assert.NotNull(message);
            Assert.DoesNotContain(attempt, message!);
        }
    }
}
