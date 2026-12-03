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
            .RequireAuthorization("staff")
            .WithSummary("Dang ky tai khoan moi (Admin/Sale)");

        group.MapPost("/refresh", RefreshAsync)
            .AllowAnonymous()
            .WithSummary("Lam moi access token");

        group.MapPost("/logout", LogoutAsync)
            .RequireAuthorization("authenticated")
            .WithSummary("Dang xuat, revoke refresh token");

        group.MapGet("/me", GetMeAsync)
            .RequireAuthorization("authenticated")
            .WithSummary("Lay thong tin nguoi dung hien tai");

        group.MapGet("/users", ListUsersAsync)
            .RequireAuthorization("staff")
            .WithSummary("Danh sach nguoi dung (Admin/Sale)");

        group.MapPut("/users/{id:guid}/toggle", ToggleUserAsync)
            .RequireAuthorization("staff")
            .WithSummary("Khoa/mo khoa tai khoan (Admin/Sale)");

        group.MapPost("/change-password", ChangePasswordAsync).RequireAuthorization("authenticated");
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

        // Generate + persist refresh token
        var refreshTokenRaw = tokenService.GenerateRefreshToken();
        var refreshTokenHash = tokenService.HashToken(refreshTokenRaw);
        await authService.CreateRefreshTokenAsync(result.Value.UserId, refreshTokenHash);

        return Results.Ok(CreateSessionResponse(result.Value, refreshTokenRaw, tokenService));
    }

    private static async Task<IResult> RegisterAsync(
        [FromBody] RegisterRequest request,
        [FromServices] AuthService authService, ClaimsPrincipal user)
    {
        var result = await authService.RegisterAsync(
            request.Email,
            request.Password,
            request.DisplayName,
            Guid.Parse(user.FindFirst("tenant_id")!.Value));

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
        var newRefreshTokenRaw = tokenService.GenerateRefreshToken();
        var newRefreshTokenHash = tokenService.HashToken(newRefreshTokenRaw);
        var rotation = await authService.RotateRefreshTokenAsync(tokenHash, newRefreshTokenHash);
        if (rotation.IsError) return Results.BadRequest(new { error = rotation.Error });
        var user = rotation.Value!;
        var role = await authService.GetUserRoleAsync(user.Id);
        var newAccessToken = tokenService.GenerateAccessToken(user.Id, user.TenantId, user.Email, role,
            user.MustChangePassword, user.SecurityStamp);

        return Results.Ok(new
        {
            accessToken = newAccessToken,
            refreshToken = newRefreshTokenRaw
        });
    }

    private static async Task<IResult> ChangePasswordAsync(ChangePasswordRequest request, ClaimsPrincipal user,
        AuthService authService, TokenService tokenService)
    {
        var refresh = tokenService.GenerateRefreshToken();
        var result = await authService.ChangePasswordAsync(
            Guid.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value), request.CurrentPassword,
            request.NewPassword, tokenService.HashToken(refresh));
        return result.IsError ? Results.BadRequest(new { error = result.Error })
            : Results.Ok(CreateSessionResponse(result.Value!, refresh, tokenService));
    }

    private static object CreateSessionResponse(LoginResult user, string refreshToken, TokenService tokens) => new
    {
        accessToken = tokens.GenerateAccessToken(user.UserId, user.TenantId, user.Email, user.Role,
            user.MustChangePassword, user.SecurityStamp),
        refreshToken,
        user = new
        {
            id = user.UserId, user.Email, user.DisplayName, user.TenantId, user.Role, user.MustChangePassword
        }
    };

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
            role,
            mustChangePassword = user.HasClaim("password_change_required", "true")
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
public record RegisterRequest(string Email, string Password, string DisplayName);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string RefreshToken);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
