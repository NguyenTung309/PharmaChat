using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Hubs;

[Authorize]
public sealed class ChatHub : Hub
{
    private readonly AppDbContext _db;

    public ChatHub(AppDbContext db)
    {
        _db = db;
    }

    public override async Task OnConnectedAsync()
    {
        // Auto-join the caller's tenant group so they receive tenant-scoped
        // broadcast events (new-conversation notifications, send errors, etc.).
        var tenantId = GetTenantId();
        if (tenantId != Guid.Empty)
            await Groups.AddToGroupAsync(Context.ConnectionId, $"tenant:{tenantId}");
        await base.OnConnectedAsync();
    }

    public async Task JoinConversation(Guid conversationId)
    {
        var tenantId = GetTenantId();
        if (tenantId == Guid.Empty) return;

        // Verify the caller has access: the conversation must belong to their tenant.
        // IgnoreQueryFilters + explicit tenant check because the hub's DI scope may
        // not have run through TenantMiddleware (SignalR WebSocket invocations).
        var accessible = await _db.Conversations
            .IgnoreQueryFilters()
            .AnyAsync(c => c.Id == conversationId && c.TenantId == tenantId);

        if (!accessible) return;

        await Groups.AddToGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    public async Task LeaveConversation(Guid conversationId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    public async Task SendMessage(Guid conversationId, string content)
    {
        await Clients.Group($"conversation:{conversationId}").SendAsync("ReceiveMessage", new
        {
            conversationId,
            content,
            senderType = "user",
            timestamp = DateTimeOffset.UtcNow
        });
    }

    public async Task NotifyNewMessage(Guid conversationId, object message)
    {
        await Clients.Group($"conversation:{conversationId}").SendAsync("ReceiveMessage", message);
    }

    public async Task NotifyTyping(Guid conversationId, string typingUser)
    {
        await Clients.Group($"conversation:{conversationId}").SendAsync("TypingIndicator", new
        {
            conversationId,
            typingUser
        });
    }

    public async Task NotifyNewConversation(object conversation)
    {
        var tenantId = GetTenantId();
        if (tenantId == Guid.Empty) return;
        await Clients.Group($"tenant:{tenantId}").SendAsync("NewConversation", conversation);
    }

    public async Task NotifyMemoryUpdated(Guid conversationId)
    {
        var tenantId = GetTenantId();
        if (tenantId == Guid.Empty) return;
        await Clients.Group($"tenant:{tenantId}").SendAsync("MemoryUpdated", new
        {
            conversationId,
            timestamp = DateTimeOffset.UtcNow
        });
    }

    private Guid GetTenantId()
    {
        return Guid.TryParse(Context.User?.FindFirst("tenant_id")?.Value, out var id) ? id : Guid.Empty;
    }
}
