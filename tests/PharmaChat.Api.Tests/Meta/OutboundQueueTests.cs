using FluentAssertions;
using PharmaChat.Api.Services;

namespace PharmaChat.Api.Tests.Meta;

public class OutboundQueueTests
{
    // Only the message record is covered here. OutboundConsumer and the
    // MassTransit publish path are dead while the MassTransit registration is
    // commented out (v8+ needs a paid license — see Program.cs), and OutboundPublisher
    // now talks to MetaService directly, so neither has a behaviour to test without
    // standing up a ConsumeContext and a real HTTP server.
    [Fact]
    public void OutboundMessage_ShouldHaveAllFields()
    {
        var message = new OutboundMessage(
            ConversationId: Guid.NewGuid(),
            TenantId: Guid.NewGuid(),
            PageId: "PAGE_123",
            RecipientPsid: "USER_456",
            Text: "Hello",
            PageAccessToken: "token");

        message.ConversationId.Should().NotBe(Guid.Empty);
        message.PageId.Should().Be("PAGE_123");
        message.RecipientPsid.Should().Be("USER_456");
        message.Text.Should().Be("Hello");
    }
}
