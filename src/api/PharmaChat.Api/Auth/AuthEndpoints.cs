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
            .RequireAuthorization("admin")
            .WithSummary("Dang ky tai khoan moi (admin only)");

        group.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .WithSummary("Lam moi access token");

        group.MapPost("/logout", LogoutAsync)
            .RequireAuthorization()
            .WithSummary("Dang xuat, revoke refresh token");

        group.MapGet("/me", GetMeAsync)
            .RequireAuthorization()
            .WithSummary("Lay thong tin nguoi dung hien tai");

        group.MapGet("/users", ListUsersAsync)
            .RequireAuthorization("admin")
            .WithSummary("Danh sach nguoi dung (admin only)");

        group.MapPut("/users/{id:guid}/toggle", ToggleUserAsync)
            .RequireAuthorization("admin")
            .WithSummary("Khoa/mo khoa tai khoan (admin only)");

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

        var accessToken = tokenService.GenerateAccessToken(
            result.Value.UserId,
            result.Value.TenantId,
            result.Value.Email,
            result.Value.Role);

        // Generate + persist refresh token
        var refreshTokenRaw = tokenService.GenerateRefreshToken();
        var refreshTokenHash = tokenService.HashToken(refreshTokenRaw);
        await authService.CreateRefreshTokenAsync(result.Value.UserId, refreshTokenHash);

        return Results.Ok(new
        {
            accessToken,
            refreshToken = refreshTokenRaw,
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

    private static async Task<IResult> RefreshAsync(
        [FromBody] RefreshRequest request,
        [FromServices] AuthService authService,
        [FromServices] TokenService tokenService)
    {
        var tokenHash = tokenService.HashToken(request.RefreshToken);
        var validateResult = await authService.ValidateRefreshTokenAsync(tokenHash);

        if (validateResult.IsError)
            return Results.BadRequest(new { error = validateResult.Error });

        // Revoke old refresh token
        var newRefreshTokenRaw = tokenService.GenerateRefreshToken();
        var newRefreshTokenHash = tokenService.HashToken(newRefreshTokenRaw);
        await authService.RevokeRefreshTokenAsync(tokenHash, newRefreshTokenHash);

        // Create new refresh token
        var userId = validateResult.Value!.UserId;
        var user = await authService.GetUserByIdAsync(userId);
        if (user is null)
            return Results.BadRequest(new { error = "User not found" });

        var role = await authService.GetUserRoleAsync(userId);
        var newAccessToken = tokenService.GenerateAccessToken(userId, user.TenantId, user.Email, role);
        await authService.CreateRefreshTokenAsync(userId, newRefreshTokenHash);

        return Results.Ok(new
        {
            accessToken = newAccessToken,
            refreshToken = newRefreshTokenRaw
        });
    }

    private static async Task<IResult> LogoutAsync(
        [FromBody] LogoutRequest request,
        ClaimsPrincipal user,
        [FromServices] AuthService authService,
        [FromServices] TokenService tokenService)
    {
        if (!string.IsNullOrEmpty(request.RefreshToken))
        {
            var tokenHash = tokenService.HashToken(request.RefreshToken);
            await authService.RevokeRefreshTokenAsync(tokenHash);
        }

        return Results.Ok(new { message = "Dang xuat thanh cong" });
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

    private static async Task<IResult> ListUsersAsync(
        ClaimsPrincipal user,
        [FromServices] AuthService authService)
    {
        var callerTenantId = Guid.Parse(user.FindFirst("tenant_id")!.Value);
        var users = await authService.GetUsersByTenantAsync(callerTenantId);
        return Results.Ok(users);
    }

    private static async Task<IResult> ToggleUserAsync(
        Guid id,
        ClaimsPrincipal user,
        [FromServices] AuthService authService)
    {
        var callerTenantId = Guid.Parse(user.FindFirst("tenant_id")!.Value);
        var result = await authService.ToggleUserActiveAsync(id, callerTenantId);
        if (result.IsError)
            return Results.BadRequest(new { error = result.Error });
        return Results.Ok(result.Value);
    }
}

public record LoginRequest(string Email, string Password);
public record RegisterRequest(string Email, string Password, string DisplayName, string TenantSlug);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);
