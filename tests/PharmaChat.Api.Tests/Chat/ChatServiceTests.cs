using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using NSubstitute;
using PharmaChat.Api.Auth;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Domain.Contacts;
using PharmaChat.Domain.Conversations;
using System.Collections.Concurrent;
using System.Text;

namespace PharmaChat.Api.Tests.Chat;

/// <summary>
/// Minimal in-memory IDistributedCache for tests. No Redis dependency.
/// </summary>
public sealed class InMemoryDistributedCache : IDistributedCache
{
    private readonly ConcurrentDictionary<string, byte[]> _store = new();

    public byte[]? Get(string key) => _store.TryGetValue(key, out var val) ? val : null;
    public Task<byte[]?> GetAsync(string key, CancellationToken ct = default)
        => Task.FromResult(Get(key));
    public void Set(string key, byte[] value, DistributedCacheEntryOptions? options = null)
        => _store[key] = value;
    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions? options = null, CancellationToken ct = default)
    { Set(key, value, options); return Task.CompletedTask; }
    public void Refresh(string key) { }
    public Task RefreshAsync(string key, CancellationToken ct = default) => Task.CompletedTask;
    public void Remove(string key) => _store.TryRemove(key, out _);
    public Task RemoveAsync(string key, CancellationToken ct = default)
    { Remove(key); return Task.CompletedTask; }
}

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

        var cache = new InMemoryDistributedCache();
        var cacheLogger = Substitute.For<ILogger<CachedConversationMeta>>();
        var cachedMeta = new CachedConversationMeta(cache, cacheLogger);

        var chatService = new ChatService(context, cachedMeta);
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
        result.Value!.Message.Content.Should().Be("Hello");
        result.Value.Message.Direction.Should().Be("in");
        result.Value.ConversationId.Should().NotBeEmpty();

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
    public async Task ReceiveInbound_ShouldCreateContactFromSenderId()
    {
        var (context, chatService) = CreateService();

        var result = await chatService.ReceiveInboundMessageAsync(
            _tenantId, "messenger", "PSID_789", "PSID_789", "Hello");

        result.IsError.Should().BeFalse();
        result.Value!.ContactId.Should().NotBeEmpty();

        var contact = await context.Contacts.SingleAsync();
        contact.ExternalId.Should().Be("PSID_789");

        var conv = await context.Conversations.SingleAsync();
        conv.ContactId.Should().Be(contact.Id);
    }

    [Fact]
    public async Task ReceiveInbound_SameSenderId_ShouldReuseContact()
    {
        var (context, chatService) = CreateService();

        var first = await chatService.ReceiveInboundMessageAsync(
            _tenantId, "messenger", "PSID_789", "PSID_789", "Hello");
        var second = await chatService.ReceiveInboundMessageAsync(
            _tenantId, "messenger", "PSID_789", "PSID_789", "World again");

        first.Value!.ContactId.Should().Be(second.Value!.ContactId);

        var contacts = await context.Contacts.ToListAsync();
        contacts.Should().HaveCount(1);
    }

    [Fact]
    public async Task ReceiveInbound_DifferentSenders_ShouldCreateSeparateContacts()
    {
        var (context, chatService) = CreateService();

        var a = await chatService.ReceiveInboundMessageAsync(
            _tenantId, "messenger", "PSID_A", "PSID_A", "Hello from A");
        var b = await chatService.ReceiveInboundMessageAsync(
            _tenantId, "messenger", "PSID_B", "PSID_B", "Hello from B");

        a.Value!.ContactId.Should().NotBe(b.Value!.ContactId);

        var contacts = await context.Contacts.ToListAsync();
        contacts.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetOrCreateContact_ShouldBeIdempotent()
    {
        var (_, chatService) = CreateService();

        var first = await chatService.GetOrCreateContactAsync(_tenantId, "PSID_XYZ");
        var second = await chatService.GetOrCreateContactAsync(_tenantId, "PSID_XYZ");

        first.Id.Should().Be(second.Id);
        first.ExternalId.Should().Be("PSID_XYZ");
    }

    [Fact]
    public async Task LoadContactFacts_ShouldReturnNewestMemoriesFirst()
    {
        var (_, chatService) = CreateService();

        var contact = await chatService.GetOrCreateContactAsync(_tenantId, "PSID_MEM");
        await chatService.SaveContactMemoryAsync(_tenantId, contact.Id, "conversation", "fact-1");
        await chatService.SaveContactMemoryAsync(_tenantId, contact.Id, "conversation", "fact-2");

        var facts = await chatService.LoadContactFactsAsync(contact.Id);

        facts.Should().HaveCount(2);
        facts[0].Should().Be("fact-2"); // newest first
        facts[1].Should().Be("fact-1");
    }

    [Fact]
    public async Task SendHumanReply_ShouldCreateMessage()
    {
        var (context, chatService) = CreateService();

        var conv = Conversation.Create(_tenantId, "facebook", "thread-123");
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();
        var convId = conv.Id;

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

    [Fact]
    public async Task GetConversationDetail_ShouldReturnNewestMessages()
    {
        var (context, chatService) = CreateService();

        var conv = Conversation.Create(_tenantId, "facebook", "thread-order-test");
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();
        var convId = conv.Id;

        // Create 60 messages with distinct timestamps
        for (int i = 0; i < 60; i++)
        {
            var msg = Message.Create(convId, _tenantId, i % 2 == 0 ? "in" : "out",
                i % 2 == 0 ? "contact" : "agent", $"Message {i}");
            msg.SetSentAt(DateTimeOffset.UtcNow.AddMinutes(-60 + i));
            context.Messages.Add(msg);
        }
        await context.SaveChangesAsync();

        var result = await chatService.GetConversationDetailAsync(convId);

        result.Should().NotBeNull();
        // BUG FIX: Before fix this returned oldest 50 (msg 0..49), now returns newest 50 (msg 10..59)
        result!.Messages.Should().HaveCount(50);
        result.Messages[0].Content.Should().Be("Message 10");
        result.Messages[49].Content.Should().Be("Message 59");
        // Verify chronological order (oldest first)
        result.Messages[0].SentAt.Should().BeBefore(result.Messages[49].SentAt);
    }

    [Fact]
    public async Task GetConversationDetail_LessThan50Messages_ShouldReturnAll()
    {
        var (context, chatService) = CreateService();

        var conv = Conversation.Create(_tenantId, "facebook", "thread-few");
        context.Conversations.Add(conv);
        await context.SaveChangesAsync();
        var convId = conv.Id;

        for (int i = 0; i < 5; i++)
        {
            var msg = Message.Create(convId, _tenantId, "in", "contact", $"Msg {i}");
            msg.SetSentAt(DateTimeOffset.UtcNow.AddMinutes(i));
            context.Messages.Add(msg);
        }
        await context.SaveChangesAsync();

        var result = await chatService.GetConversationDetailAsync(convId);

        result.Should().NotBeNull();
        result!.Messages.Should().HaveCount(5);
        result.Messages[0].Content.Should().Be("Msg 0");
        result.Messages[4].Content.Should().Be("Msg 4");
    }
}