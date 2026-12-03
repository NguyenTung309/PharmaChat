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
        if (tenantId == Guid.Empty) throw new HubException("Conversation unavailable");

        // Verify the caller has access: the conversation must belong to their tenant.
        // IgnoreQueryFilters + explicit tenant check because the hub's DI scope may
        // not have run through TenantMiddleware (SignalR WebSocket invocations).
        var accessible = await _db.Conversations
            .IgnoreQueryFilters()
            .AnyAsync(c => c.Id == conversationId && c.TenantId == tenantId);

        if (!accessible) throw new HubException("Conversation unavailable");

        await Groups.AddToGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    public async Task LeaveConversation(Guid conversationId)
    {
        var tenantId = GetTenantId();
        if (tenantId == Guid.Empty || !await _db.Conversations.IgnoreQueryFilters()
            .AnyAsync(c => c.Id == conversationId && c.TenantId == tenantId))
            throw new HubException("Conversation unavailable");
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    private Guid GetTenantId()
    {
        return Guid.TryParse(Context.User?.FindFirst("tenant_id")?.Value, out var id) ? id : Guid.Empty;
    }
}
