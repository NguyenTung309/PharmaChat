using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace PharmaChat.Api.Hubs;

[Authorize]
public sealed class ChatHub : Hub
{
    public async Task JoinConversation(Guid conversationId)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    public async Task LeaveConversation(Guid conversationId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conversation:{conversationId}");
    }

    public async Task SendMessage(Guid conversationId, string content)
    {
        // Broadcast to all clients in conversation group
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
        await Clients.All.SendAsync("NewConversation", conversation);
    }
}
