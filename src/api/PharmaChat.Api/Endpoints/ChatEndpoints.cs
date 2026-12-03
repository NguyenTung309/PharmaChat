using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Services;
using PharmaChat.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace PharmaChat.Api.Endpoints;

public static class ChatEndpoints
{
    public static IEndpointRouteBuilder MapChat(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/chat").WithTags("Chat").RequireAuthorization("staff");

        group.MapGet("/conversations", GetConversationsAsync);
        group.MapGet("/conversations/{id:guid}", GetConversationDetailAsync);
        group.MapPost("/conversations/{id:guid}/reply", SendReplyAsync);
        group.MapPost("/conversations/inbound", ReceiveInboundAsync);
        group.MapPost("/conversations/{id:guid}/takeover", (Guid id, ChangeModeRequest request, ClaimsPrincipal user, ConversationModeService modes, CancellationToken ct) =>
            ChangeModeAsync(id, "human", request, user, modes, ct));
        group.MapPost("/conversations/{id:guid}/return-to-ai", (Guid id, ChangeModeRequest request, ClaimsPrincipal user, ConversationModeService modes, CancellationToken ct) =>
            ChangeModeAsync(id, "ai", request, user, modes, ct));
        group.MapGet("/pages", async (AppDbContext db, CancellationToken ct) => Results.Ok(await db.MetaAssets
            .Where(a => a.AssetType == "page" && a.IsActive).Select(a => new { a.Id, a.Name }).ToListAsync(ct)));

        return app;
    }

    private static async Task<IResult> GetConversationsAsync(ChatService chatService, ClaimsPrincipal user,
        string? search, string? replyMode, Guid? pageId, int? page, int? pageSize)
    {
        var p = page ?? 1; var size = pageSize ?? 50;
        if (p < 1 || p > 100000 || size < 1 || size > 100 || search?.Length > 200 || replyMode is not (null or "ai" or "human"))
            return Results.BadRequest(new ChatErrorResponse("Bộ lọc hội thoại không hợp lệ"));
        try { return Results.Ok(await chatService.QueryConversationsAsync(search, replyMode, pageId, p, size, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!))); }
        catch (ArgumentException) { return Results.BadRequest(new ChatErrorResponse("Page không khả dụng")); }
    }

    private static async Task<IResult> ChangeModeAsync(Guid id, string mode, ChangeModeRequest request,
        ClaimsPrincipal user, ConversationModeService modes, CancellationToken ct)
    {
        if (request.ExpectedRevision < 0) return Results.BadRequest(new ChatErrorResponse("Revision không hợp lệ"));
        try
        {
            var conv = await modes.ChangeModeAsync(id, mode, request.ExpectedRevision, Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!), ct);
            return conv is null ? Results.NotFound() : Results.Ok(new ConversationModeResponse(conv.ReplyMode, conv.ModeRevision, conv.ModeChangedAt, conv.ModeChangedBy));
        }
        catch (ConversationModeConflictException ex) { return Results.Conflict(new ChatErrorResponse(ex.Message)); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new ChatErrorResponse("mode_changed")); }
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

        var result = await chatService.SendHumanReplyAsync(id, request.Content, userId, request.ClientRequestId, request.ExpectedModeRevision);
        if (result.IsError)
        {
            if (result.Error is "takeover_required" or "mode_changed") return Results.Conflict(new ChatErrorResponse(result.Error));
            return Results.BadRequest(new ChatErrorResponse(result.Error!));
        }

        return Results.Ok(result.Value);
    }

    private static async Task<IResult> ReceiveInboundAsync(
        [FromBody] InboundMessageRequest request, ChatService chatService, IHubContext<ChatHub> hubContext,
        ITenantAccessor tenant)
    {
        var result = await chatService.ReceiveInboundMessageAsync(
            tenant.TenantId, request.Platform, request.ExternalThreadId, request.SenderId, request.Content);

        if (result.IsError)
            return Results.BadRequest(new ChatErrorResponse(result.Error!));

        return Results.Ok(result.Value);
    }
}

public record InboundMessageRequest(
    string Platform, 
    string ExternalThreadId, 
    string SenderId, 
    string Content);
