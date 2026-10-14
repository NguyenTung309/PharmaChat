using FluentAssertions;
using PharmaChat.Api.Auth;

namespace PharmaChat.Api.Tests.Auth;

public sealed class PasswordHashingTests
{
    private const string TestPassword = "MySecureP@ssw0rd!";

    [Fact]
    public void HashPassword_ShouldReturnV2Format()
    {
        var hash = AuthService.HashPassword(TestPassword);

        hash.Should().StartWith("v2.");
        var parts = hash[3..].Split('.');
        parts.Should().HaveCount(2);
        Convert.FromBase64String(parts[0]).Length.Should().Be(16); // salt
        Convert.FromBase64String(parts[1]).Length.Should().Be(32); // hash
    }

    [Fact]
    public void HashPassword_ShouldProduceDifferentHashes()
    {
        var hash1 = AuthService.HashPassword(TestPassword);
        var hash2 = AuthService.HashPassword(TestPassword);

        hash1.Should().NotBe(hash2, "each hash uses a random salt");
    }
}
