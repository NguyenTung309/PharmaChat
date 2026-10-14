using FluentAssertions;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using PharmaChat.Api.Auth;

namespace PharmaChat.Api.Tests.Auth;

public class TokenServiceTests
{
    private readonly TokenService _tokenService;
    private readonly JwtSettings _settings;

    public TokenServiceTests()
    {
        _settings = new JwtSettings
        {
            SigningKey = "test-secret-key-that-is-at-least-32-chars-long",
            Issuer = "PharmaChat",
            Audience = "PharmaChat",
            ExpirationMinutes = 15
        };
        _tokenService = new TokenService(_settings);
    }

    [Fact]
    public void GenerateToken_ShouldReturnValidJwt()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var email = "test@example.com";
        var role = "Admin";

        // Act
        var token = _tokenService.GenerateAccessToken(userId, tenantId, email, role);

        // Assert
        token.Should().NotBeNullOrEmpty();
        
        var handler = new JwtSecurityTokenHandler();
        var jwtToken = handler.ReadJwtToken(token);
        
        // Check claims using ClaimTypes constants
        jwtToken.Claims.Should().Contain(c => 
            c.Type == ClaimTypes.NameIdentifier && c.Value == userId.ToString());
        jwtToken.Claims.Should().Contain(c => 
            c.Type == ClaimTypes.Email && c.Value == email);
        jwtToken.Claims.Should().Contain(c => 
            c.Type == "tenant_id" && c.Value == tenantId.ToString());
        jwtToken.Claims.Should().Contain(c => 
            c.Type == ClaimTypes.Role && c.Value == role);
        jwtToken.Issuer.Should().Be(_settings.Issuer);
        jwtToken.Audiences.Should().Contain(_settings.Audience);
    }

    [Fact]
    public void GenerateToken_ShouldHaveCorrectExpiration()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var email = "test@example.com";
        var role = "Admin";

        // Act
        var token = _tokenService.GenerateAccessToken(userId, tenantId, email, role);

        // Assert
        var handler = new JwtSecurityTokenHandler();
        var jwtToken = handler.ReadJwtToken(token);
        
        var expectedExpiry = DateTime.UtcNow.AddMinutes(_settings.ExpirationMinutes);
        jwtToken.ValidTo.Should().BeCloseTo(expectedExpiry, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void GenerateToken_ShouldHaveJtiClaim()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var email = "test@example.com";
        var role = "Admin";

        // Act
        var token = _tokenService.GenerateAccessToken(userId, tenantId, email, role);

        // Assert
        var handler = new JwtSecurityTokenHandler();
        var jwtToken = handler.ReadJwtToken(token);
        
        jwtToken.Claims.Should().Contain(c => 
            c.Type == JwtRegisteredClaimNames.Jti);
    }
}

