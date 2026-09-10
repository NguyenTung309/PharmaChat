using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;

namespace PharmaChat.Api.Tests.Chat;

public class ChatServiceTests
{
    private readonly Guid _tenantId = Guid.NewGuid();

    private (AppDbContext context, ChatService chatService) CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        var tenantAccessor = new TenantAccessor();
        tenantAccessor.Set(_tenantId);

        var context = new AppDbContext(options, tenantAccessor);
        context.Database.EnsureCreated();

        var chatService = new ChatService(context);
        return (context, chatService);
    }

    [Fact]
    public async Task GetConversations_ShouldReturnEmptyList()
    {
        var (context, chatService) = CreateService();
        var result = await chatService.GetConversationsAsync();
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task ReceiveInbound_ShouldCreateConversationAndMessage()
    {
        var (context, chatService) = CreateService();

        var result = await chatService.ReceiveInboundMessageAsync(
            _tenantId, "facebook", "thread-123", "sender-456", "Hello");

        result.IsError.Should().BeFalse();
        result.Value!.Content.Should().Be("Hello");
        result.Value.Direction.Should().Be("in");

        var convs = await context.Conversations.ToListAsync();
        convs.Should().HaveCount(1);

        var messages = await context.Messages.ToListAsync();
        messages.Should().HaveCount(1);
    }

    [Fact]
    public async Task ReceiveInbound_SameThread_ShouldReuseConversation()
    {
        var (context, chatService) = CreateService();

        await chatService.ReceiveInboundMessageAsync(_tenantId, "facebook", "thread-123", "sender-456", "Hello");
        await chatService.ReceiveInboundMessageAsync(_tenantId, "facebook", "thread-123", "sender-456", "World");

        var convs = await context.Conversations.ToListAsync();
        convs.Should().HaveCount(1);

        var messages = await context.Messages.ToListAsync();
        messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task SendHumanReply_ShouldCreateMessage()
    {
        var (context, chatService) = CreateService();

        // Create conversation first
        var conv = Conversation.Create(_tenantId, "facebook", "thread-123");
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();
        var convId = conv.Id;

        // Now send reply
        var result = await chatService.SendHumanReplyAsync(convId, "Reply from sale", Guid.NewGuid());

        result.IsError.Should().BeFalse();
        result.Value!.Content.Should().Be("Reply from sale");
        result.Value.Direction.Should().Be("out");
        result.Value.SenderType.Should().Be("user");
    }

    [Fact]
    public async Task SendHumanReply_InvalidConversation_ShouldReturnError()
    {
        var (context, chatService) = CreateService();
        var result = await chatService.SendHumanReplyAsync(Guid.NewGuid(), "Reply", Guid.NewGuid());
        result.IsError.Should().BeTrue();
        result.Error.Should().Contain("Khong tim thay");
    }

    [Fact]
    public async Task SendAiReply_ShouldCreateMessage()
    {
        var (context, chatService) = CreateService();

        var conv = Conversation.Create(_tenantId, "facebook", "thread-123");
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();
        var convId = conv.Id;

        var result = await chatService.SendAiReplyAsync(convId, "AI reply here");

        result.IsError.Should().BeFalse();
        result.Value!.SenderType.Should().Be("agent");
    }

    [Fact]
    public async Task GetConversationDetail_ShouldReturnMessages()
    {
        var (context, chatService) = CreateService();

        var conv = Conversation.Create(_tenantId, "facebook", "thread-123");
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();
        var convId = conv.Id;

        await chatService.SendHumanReplyAsync(convId, "Hello", Guid.NewGuid());
        await chatService.SendHumanReplyAsync(convId, "Reply", Guid.NewGuid());

        var result = await chatService.GetConversationDetailAsync(convId);

        result.Should().NotBeNull();
        result!.Messages.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetConversationDetail_InvalidId_ShouldReturnNull()
    {
        var (context, chatService) = CreateService();
        var result = await chatService.GetConversationDetailAsync(Guid.NewGuid());
        result.Should().BeNull();
    }
}
