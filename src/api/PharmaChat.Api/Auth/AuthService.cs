using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Auth;
using PharmaChat.Domain.Tenants;

namespace PharmaChat.Api.Auth;

public sealed class AuthService
{
    private readonly AppDbContext _db;

    public AuthService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<Result<LoginResult>> LoginAsync(string email, string password)
    {
        var user = await _db.Users
            .FirstOrDefaultAsync(u => u.Email == email && !u.IsDeleted);

        if (user is null)
            return Result<LoginResult>.Fail("Email hoac mat khau khong dung");

        if (!VerifyPassword(password, user.PasswordHash))
            return Result<LoginResult>.Fail("Email hoac mat khau khong dung");

        if (!user.IsActive)
            return Result<LoginResult>.Fail("Tai khoan da bi khoa");

        // Get role name
        var role = await _db.UserRoles
            .Where(ur => ur.UserId == user.Id)
            .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
            .FirstOrDefaultAsync() ?? "Sale";

        user.RecordLogin();
        await _db.SaveChangesAsync();

        return Result<LoginResult>.Ok(new LoginResult(
            user.Id,
            user.TenantId,
            user.Email,
            user.DisplayName,
            role));
    }

    public async Task<Result<Guid>> RegisterAsync(string email, string password, string displayName, string tenantSlug)
    {
        // Check if tenant exists
        var tenant = await _db.Tenants
            .FirstOrDefaultAsync(t => t.Slug == tenantSlug && !t.IsDeleted);

        if (tenant is null)
            return Result<Guid>.Fail("Tenant khong ton tai");

        // Check if user already exists
        var existingUser = await _db.Users
            .FirstOrDefaultAsync(u => u.Email == email && u.TenantId == tenant.Id);

        if (existingUser is not null)
            return Result<Guid>.Fail("Email da duoc su dung");

        // Create user
        var user = User.Create(
            tenant.Id,
            displayName,
            email,
            HashPassword(password));

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        // Assign default role
        var saleRole = await _db.Roles
            .FirstOrDefaultAsync(r => r.TenantId == tenant.Id && r.Name == "Sale");

        if (saleRole is not null)
        {
            _db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = saleRole.Id });
            await _db.SaveChangesAsync();
        }

        return Result<Guid>.Ok(user.Id);
    }

    private static string HashPassword(string password)
    {
        using var sha256 = SHA256.Create();
        var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
        return Convert.ToBase64String(bytes);
    }

    private static bool VerifyPassword(string password, string hash)
    {
        return HashPassword(password) == hash;
    }
}

public record LoginResult(Guid UserId, Guid TenantId, string Email, string DisplayName, string Role);

public class Result<T>
{
    public bool IsError { get; }
    public string? Error { get; }
    public T? Value { get; }

    private Result(bool isError, string? error, T? value)
    {
        IsError = isError;
        Error = error;
        Value = value;
    }

    public static Result<T> Ok(T value) => new(false, null, value);
    public static Result<T> Fail(string error) => new(true, error, default);
}
