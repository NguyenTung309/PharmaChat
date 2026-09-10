using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PharmaChat.Api.Services;

namespace PharmaChat.Api.Endpoints;

public static class KbEndpoints
{
    public static IEndpointRouteBuilder MapKb(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/kb").WithTags("Knowledge Base").RequireAuthorization();

        // Modules
        group.MapGet("/modules", GetModulesAsync);
        group.MapGet("/modules/{id:guid}", GetModuleDetailAsync);
        group.MapPost("/modules", CreateModuleAsync).RequireAuthorization("admin");
        group.MapPut("/modules/{id:guid}", UpdateModuleAsync).RequireAuthorization("admin");
        group.MapDelete("/modules/{id:guid}", DeleteModuleAsync).RequireAuthorization("admin");

        // Versions
        group.MapGet("/modules/{moduleId:guid}/versions", GetVersionsAsync);
        group.MapPost("/modules/{moduleId:guid}/versions", CreateVersionAsync).RequireAuthorization("admin");
        group.MapGet("/versions/{id:guid}", GetVersionAsync);
        group.MapPut("/versions/{id:guid}", UpdateVersionAsync).RequireAuthorization("admin");
        group.MapPost("/versions/{id:guid}/upload", UploadFileAsync).RequireAuthorization("admin");
        group.MapPost("/versions/{id:guid}/deploy", DeployVersionAsync).RequireAuthorization("admin");
        group.MapPost("/versions/{id:guid}/rollback", RollbackVersionAsync).RequireAuthorization("admin");

        return app;
    }

    private static async Task<IResult> GetModulesAsync(KbService kbService)
    {
        var modules = await kbService.GetModulesAsync();
        return Results.Ok(modules);
    }

    private static async Task<IResult> GetModuleDetailAsync(Guid id, KbService kbService)
    {
        var result = await kbService.GetModuleDetailAsync(id);
        if (result is null)
            return Results.NotFound(new KbErrorResponse("Khong tim thay module"));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateModuleAsync(
        [FromBody] CreateModuleRequest request, KbService kbService)
    {
        var result = await kbService.CreateModuleAsync(request);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Created($"/api/kb/modules/{result.Value!.Id}", result.Value);
    }

    private static async Task<IResult> UpdateModuleAsync(
        Guid id, [FromBody] UpdateModuleRequest request, KbService kbService)
    {
        var result = await kbService.UpdateModuleAsync(id, request);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> DeleteModuleAsync(Guid id, KbService kbService)
    {
        var result = await kbService.DeleteModuleAsync(id);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.NoContent();
    }

    private static async Task<IResult> GetVersionsAsync(Guid moduleId, KbService kbService)
    {
        var detail = await kbService.GetModuleDetailAsync(moduleId);
        if (detail is null)
            return Results.NotFound(new KbErrorResponse("Khong tim thay module"));
        return Results.Ok(detail.Versions);
    }

    private static async Task<IResult> CreateVersionAsync(Guid moduleId, KbService kbService)
    {
        var result = await kbService.CreateVersionAsync(moduleId);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Created($"/api/kb/versions/{result.Value!.Id}", result.Value);
    }

    private static async Task<IResult> GetVersionAsync(Guid id, KbService kbService)
    {
        var result = await kbService.GetVersionAsync(id);
        if (result.IsError)
            return Results.NotFound(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> UpdateVersionAsync(
        Guid id, [FromBody] CreateVersionRequest request, KbService kbService)
    {
        var result = await kbService.UpdateVersionContentAsync(id, request.ContentMd);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> UploadFileAsync(
        Guid id, IFormFile file, KbService kbService)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension != ".txt" && extension != ".md")
            return Results.BadRequest(new KbErrorResponse("Chi ho tro file .txt va .md"));

        if (file.Length > 10 * 1024 * 1024)
            return Results.BadRequest(new KbErrorResponse("File qua lon (max 10MB)"));

        using var reader = new StreamReader(file.OpenReadStream());
        var content = await reader.ReadToEndAsync();

        var result = await kbService.UploadFileAsync(id, content);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> DeployVersionAsync(Guid id, KbService kbService)
    {
        var result = await kbService.DeployVersionAsync(id);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }

    private static async Task<IResult> RollbackVersionAsync(Guid id, KbService kbService)
    {
        var result = await kbService.RollbackVersionAsync(id);
        if (result.IsError)
            return Results.BadRequest(new KbErrorResponse(result.Error!));
        return Results.Ok(result.Value);
    }
}
