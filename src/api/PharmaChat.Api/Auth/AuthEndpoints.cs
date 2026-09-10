using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PharmaChat.Api.Auth;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .WithSummary("Dang nhap voi email/mat khau");

        group.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .WithSummary("Dang ky tai khoan moi");

        group.MapGet("/me", GetMeAsync)
            .RequireAuthorization()
            .WithSummary("Lay thong tin nguoi dung hien tai");

        return app;
    }

    private static async Task<IResult> LoginAsync(
        [FromBody] LoginRequest request,
        [FromServices] AuthService authService,
        [FromServices] TokenService tokenService)
    {
        var result = await authService.LoginAsync(request.Email, request.Password);
        
        if (result.IsError)
            return Results.BadRequest(new { error = result.Error });

        if (result.Value is null)
            return Results.BadRequest(new { error = "Login failed" });

        var token = tokenService.GenerateToken(
            result.Value.UserId,
            result.Value.TenantId,
            result.Value.Email,
            result.Value.Role);

        return Results.Ok(new
        {
            token,
            user = new
            {
                id = result.Value.UserId,
                email = result.Value.Email,
                displayName = result.Value.DisplayName,
                tenantId = result.Value.TenantId,
                role = result.Value.Role
            }
        });
    }

    private static async Task<IResult> RegisterAsync(
        [FromBody] RegisterRequest request,
        [FromServices] AuthService authService)
    {
        var result = await authService.RegisterAsync(
            request.Email,
            request.Password,
            request.DisplayName,
            request.TenantSlug);

        if (result.IsError)
            return Results.BadRequest(new { error = result.Error });

        return Results.Ok(new { message = "Dang ky thanh cong", userId = result.Value });
    }

    private static IResult GetMeAsync(ClaimsPrincipal user)
    {
        var userId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var email = user.FindFirst(ClaimTypes.Email)?.Value;
        var tenantId = user.FindFirst("tenant_id")?.Value;
        var role = user.FindFirst(ClaimTypes.Role)?.Value;

        return Results.Ok(new
        {
            id = userId,
            email,
            tenantId,
            role
        });
    }
}

public record LoginRequest(string Email, string Password);
public record RegisterRequest(string Email, string Password, string DisplayName, string TenantSlug);
