using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PharmaChat.Api.Endpoints;

public sealed record UpdateSuggestionRequest(string Question, string SuggestedAnswer, string ModuleCode);

public static class SelfLearningEndpoints
{
    public static IEndpointRouteBuilder MapSelfLearning(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/suggestions").WithTags("Self-learning").RequireAuthorization();

        group.MapGet("/", GetSuggestionsAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapPost("/{id:guid}/approve", ApproveAsync);
        group.MapPost("/{id:guid}/reject", RejectAsync);
        group.MapPost("/analyze", AnalyzeAsync);

        return app;
    }

    private static async Task<IResult> GetSuggestionsAsync(
        [FromQuery] string? status,
        ClaimsPrincipal user,
        Services.SelfLearningService service,
        Persistence.AppDbContext db)
    {
        var tenantId = Guid.Parse(user.FindFirst("tenant_id")!.Value);
        var suggestions = await service.GetSuggestionsAsync(tenantId, status);
        return Results.Ok(suggestions);
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        [FromBody] UpdateSuggestionRequest request,
        Services.SelfLearningService service)
    {
        var result = await service.UpdateAsync(id, request.Question, request.SuggestedAnswer, request.ModuleCode);
        return result ? Results.Ok(new { message = "Updated" }) : Results.BadRequest(new { error = "Suggestion not found, already processed, or invalid content" });
    }

    private static async Task<IResult> ApproveAsync(
        Guid id,
        ClaimsPrincipal user,
        Services.SelfLearningService service)
    {
        var userId = Guid.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var result = await service.ApproveAsync(id, userId);
        return result ? Results.Ok(new { message = "Approved" }) : Results.BadRequest(new { error = "Suggestion not found or already processed" });
    }

    private static async Task<IResult> RejectAsync(
        Guid id,
        ClaimsPrincipal user,
        Services.SelfLearningService service)
    {
        var userId = Guid.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var result = await service.RejectAsync(id, userId);
        return result ? Results.Ok(new { message = "Rejected" }) : Results.BadRequest(new { error = "Suggestion not found or already processed" });
    }

    private static async Task<IResult> AnalyzeAsync(
        ClaimsPrincipal user,
        Services.SelfLearningService service)
    {
        var tenantId = Guid.Parse(user.FindFirst("tenant_id")!.Value);
        var suggestions = await service.AnalyzeAsync(tenantId);
        return Results.Ok(new { count = suggestions.Count, suggestions });
    }
}
