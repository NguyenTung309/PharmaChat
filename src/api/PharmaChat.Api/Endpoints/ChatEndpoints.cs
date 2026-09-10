using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Services;

namespace PharmaChat.Api.Endpoints;

public static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChat(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/chat").WithTags("Chat").RequireAuthorization();

        group.MapGet("/conversations", GetConversationsAsync);
        group.MapGet("/conversations/{id:guid}", GetConversationDetailAsync);
        group.MapPost("/conversations/{id:guid}/reply", SendReplyAsync);
        group.MapPost("/conversations/inbound", ReceiveInboundAsync);

        return app;
    }

    private static async Task<IResult> GetConversationsAsync(ChatService chatService)
    {
        var conversations = await chatService.GetConversationsAsync();
        return Results.Ok(conversations);
    }

    private static async Task<IResult> GetConversationDetailAsync(Guid id, ChatService chatService)
    {
        var result = await chatService.GetConversationDetailAsync(id);
        if (result is null)
            return Results.NotFound(new ChatErrorResponse("Khong tim thay cuoc tro chuyen"));
        return Results.Ok(result);
    }

    private static async Task<IResult> SendReplyAsync(
        Guid id, [FromBody] SendMessageRequest request, 
        ClaimsPrincipal user, ChatService chatService, IHubContext<ChatHub> hubContext)
    {
        var userIdClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
            return Results.Unauthorized();

        var result = await chatService.SendHumanReplyAsync(id, request.Content, userId);
        if (result.IsError)
            return Results.BadRequest(new ChatErrorResponse(result.Error!));

        // Broadcast via SignalR
        await hubContext.Clients.Group($"conversation:{id}").SendAsync("ReceiveMessage", result.Value);

        return Results.Ok(result.Value);
    }

    private static async Task<IResult> ReceiveInboundAsync(
        [FromBody] InboundMessageRequest request, ChatService chatService, IHubContext<ChatHub> hubContext)
    {
        var result = await chatService.ReceiveInboundMessageAsync(
            request.TenantId, request.Platform, request.ExternalThreadId, request.SenderId, request.Content);

        if (result.IsError)
            return Results.BadRequest(new ChatErrorResponse(result.Error!));

        // Broadcast via SignalR
        await hubContext.Clients.Group($"conversation:{request.ConversationId}").SendAsync("ReceiveMessage", result.Value);

        return Results.Ok(result.Value);
    }
}

public record InboundMessageRequest(
    Guid TenantId, 
    string Platform, 
    string ExternalThreadId, 
    string SenderId, 
    string Content,
    Guid? ConversationId);
