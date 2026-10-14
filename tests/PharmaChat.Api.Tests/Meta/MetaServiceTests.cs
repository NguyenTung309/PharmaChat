using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;

namespace PharmaChat.Api.Tests.Meta;

public class MetaServiceTests
{
    private readonly IConfiguration _config;
    private readonly AppDbContext _db;
    private readonly MetaService _sut;
    private readonly Guid _tenantId;

    public MetaServiceTests()
    {
        _config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Meta:AppId"] = "test-app-id",
            ["Meta:AppSecret"] = "test-app-secret",
            ["Meta:RedirectUri"] = "http://localhost:5000/api/admin/meta/callback",
            ["Meta:EncryptionKey"] = "01234567890123456789012345678901",
        }).Build();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString()).Options;
        // The accessor tenant must match the tenant the tests write under, or the
        // global query filter hides the row on read and the assertion fails for a
        // reason that has nothing to do with the code under test.
        _tenantId = Guid.NewGuid();
        var tenantAccessor = Substitute.For<ITenantAccessor>();
        tenantAccessor.TenantId.Returns(_tenantId);
        _db = new AppDbContext(options, tenantAccessor);
        var httpFactory = Substitute.For<IHttpClientFactory>();
        var logger = Substitute.For<ILogger<MetaService>>();
        _sut = new MetaService(_db, httpFactory, _config, logger);
    }

    [Fact]
    public void EncryptDecrypt_Roundtrip_ShouldReturnOriginal()
    {
        var plain = "EAAxZA framebuffer test token 12345";
        var encrypted = _sut.EncryptToken(plain);
        encrypted.Should().NotBe(plain);
        var decrypted = _sut.DecryptToken(encrypted);
        decrypted.Should().Be(plain);
    }

    [Fact]
    public void EncryptToken_SameInput_DifferentIV_ShouldProduceDifferentOutput()
    {
        var plain = "same-token";
        var enc1 = _sut.EncryptToken(plain);
        var enc2 = _sut.EncryptToken(plain);
        enc1.Should().NotBe(enc2);
    }

    [Fact]
    public void DecryptToken_InvalidBase64_ShouldThrow()
    {
        Action act = () => _sut.DecryptToken("not-valid-base64!!!");
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void BuildFacebookOAuthUrl_ShouldContainAllRequiredParams()
    {
        var url = _sut.BuildFacebookOAuthUrl("test-state-123");
        url.Should().Contain("client_id=test-app-id");
        url.Should().Contain("state=test-state-123");
        url.Should().Contain("scope=");
        url.Should().Contain("pages_show_list");
        url.Should().Contain("pages_messaging");
        url.Should().Contain("response_type=code");
        url.Should().Contain("dialog/oauth");
    }

    [Fact]
    public void BuildFacebookOAuthUrl_ShouldEncodeRedirectUri()
    {
        var url = _sut.BuildFacebookOAuthUrl("state");
        url.Should().Contain("redirect_uri=");
    }

    [Fact]
    public void BuildFacebookOAuthUrl_MissingAppId_ShouldThrow()
    {
        var badConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Meta:AppId"] = null,
            ["Meta:RedirectUri"] = "http://localhost/callback",
        }).Build();
        var httpFactory = Substitute.For<IHttpClientFactory>();
        var logger = Substitute.For<ILogger<MetaService>>();
        var badSut = new MetaService(_db, httpFactory, badConfig, logger);
        Action act = () => badSut.BuildFacebookOAuthUrl("state");
        act.Should().Throw<InvalidOperationException>().WithMessage("*AppId*");
    }

    [Fact]
    public void BuildFacebookOAuthUrl_MissingRedirectUri_ShouldThrow()
    {
        var badConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Meta:AppId"] = "test",
            ["Meta:RedirectUri"] = null,
        }).Build();
        var httpFactory = Substitute.For<IHttpClientFactory>();
        var logger = Substitute.For<ILogger<MetaService>>();
        var badSut = new MetaService(_db, httpFactory, badConfig, logger);
        Action act = () => badSut.BuildFacebookOAuthUrl("state");
        act.Should().Throw<InvalidOperationException>().WithMessage("*RedirectUri*");
    }

    [Fact]
    public async Task GenerateOAuthStateAsync_ShouldReturnBase64String()
    {
        var state = await _sut.GenerateOAuthStateAsync(Guid.NewGuid(), Guid.NewGuid());
        state.Should().NotBeNullOrWhiteSpace();
        var bytes = Convert.FromBase64String(state);
        bytes.Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GenerateOAuthStateAsync_ShouldCreateDbEntry()
    {
        var state = await _sut.GenerateOAuthStateAsync(_tenantId, Guid.NewGuid());
        _db.MetaOAuthStates.Should().Contain(s => s.TenantId == _tenantId);
    }

    [Fact]
    public async Task DisconnectAsync_WithNoConnection_ShouldNotThrow()
    {
        await _sut.Invoking(s => s.DisconnectAsync(Guid.NewGuid(), CancellationToken.None))
            .Should().NotThrowAsync();
    }

    [Fact]
    public async Task GetConnectionAsync_NoData_ShouldReturnNull()
    {
        var result = await _sut.GetConnectionAsync(Guid.NewGuid(), CancellationToken.None);
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPagesAsync_NoData_ShouldReturnEmpty()
    {
        var result = await _sut.GetPagesAsync(Guid.NewGuid(), CancellationToken.None);
        result.Should().BeEmpty();
    }
}
