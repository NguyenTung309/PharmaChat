using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Auth;
using PharmaChat.Domain.Tenants;

namespace PharmaChat.Api.Auth;

public sealed class AuthService
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 100_000;
    private const string HashPrefix = "v2.";

    private readonly AppDbContext _db;

    public AuthService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<Result<LoginResult>> LoginAsync(string email, string password)
    {
        // Login is cross-tenant: a user authenticates with email alone (no JWT yet).
        var user = await _db.Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email == email);

        if (user is null)
            return Result<LoginResult>.Fail("Email hoac mat khau khong dung");

        if (!VerifyPassword(password, user.PasswordHash))
            return Result<LoginResult>.Fail("Email hoac mat khau khong dung");

        if (!user.IsActive || !await _db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == user.TenantId && t.IsActive))
            return Result<LoginResult>.Fail("Tai khoan da bi khoa");

        // Auto-upgrade legacy SHA256 hash to PBKDF2
        if (!user.PasswordHash.StartsWith(HashPrefix, StringComparison.Ordinal))
        {
            var mustChangePassword = user.MustChangePassword;
            user.SetPassword(HashPassword(password));
            if (mustChangePassword) user.RequirePasswordChange();
            await _db.SaveChangesAsync();
        }

        // Get role name (IgnoreQueryFilters: Roles/Roles are tenant-scoped but
        // we must find the role for the user we already have, regardless of tenant).
        var role = await _db.UserRoles.IgnoreQueryFilters()
            .Where(ur => ur.UserId == user.Id)
            .Join(_db.Roles.IgnoreQueryFilters(), ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
            .FirstOrDefaultAsync() ?? "Sale";

        user.RecordLogin();
        await _db.SaveChangesAsync();

        return Result<LoginResult>.Ok(new LoginResult(
            user.Id,
            user.TenantId,
            user.Email,
            user.DisplayName,
            role, user.MustChangePassword, user.SecurityStamp));
    }

    public async Task<Result<Guid>> RegisterAsync(string email, string password, string displayName, Guid tenantId)
    {
        var tenant = await _db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId && t.IsActive);

        if (tenant is null)
            return Result<Guid>.Fail("Tenant khong ton tai");

        var existingUser = await _db.Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email == email && u.TenantId == tenant.Id);

        if (existingUser is not null)
            return Result<Guid>.Fail("Email da duoc su dung");

        var user = User.Create(
            tenant.Id,
            displayName,
            email,
            HashPassword(password));

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var saleRole = await _db.Roles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenant.Id && r.Name == "Sale");

        if (saleRole is not null)
        {
            _db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = saleRole.Id });
            await _db.SaveChangesAsync();
        }

        return Result<Guid>.Ok(user.Id);
    }

    public async Task<RefreshToken> CreateRefreshTokenAsync(Guid userId, string tokenHash)
    {
        var refreshToken = RefreshToken.Create(userId, tokenHash, DateTimeOffset.UtcNow.AddDays(30));
        _db.RefreshTokens.Add(refreshToken);
        await _db.SaveChangesAsync();
        return refreshToken;
    }

    public async Task<Result<RefreshToken>> ValidateRefreshTokenAsync(string tokenHash)
    {
        var refreshToken = await _db.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash);

        if (refreshToken is null || !refreshToken.IsActive)
            return Result<RefreshToken>.Fail("Invalid refresh token");

        var user = await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == refreshToken.UserId);
        if (user is null || !user.IsActive ||
            !await _db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == user.TenantId && t.IsActive))
            return Result<RefreshToken>.Fail("Invalid refresh token");

        return Result<RefreshToken>.Ok(refreshToken);
    }

    public async Task<Result<User>> RotateRefreshTokenAsync(string tokenHash, string replacementHash)
        => await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            return await RotateRefreshTokenCoreAsync(tokenHash, replacementHash);
        });

    private async Task<Result<User>> RotateRefreshTokenCoreAsync(string tokenHash, string replacementHash)
    {
        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        // Lock the token before validation so concurrent refreshes cannot both rotate it.
        if (_db.Database.IsRelational())
            await _db.RefreshTokens.FromSqlInterpolated(
                $"SELECT * FROM refresh_tokens WITH (UPDLOCK, HOLDLOCK) WHERE token_hash = {tokenHash}").LoadAsync();

        var result = await ValidateRefreshTokenAsync(tokenHash);
        if (result.IsError) return Result<User>.Fail(result.Error!);
        var user = (await GetUserByIdAsync(result.Value!.UserId))!;
        result.Value.Revoke(replacementHash);
        _db.RefreshTokens.Add(RefreshToken.Create(user.Id, replacementHash, DateTimeOffset.UtcNow.AddDays(30)));
        await _db.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result<User>.Ok(user);
    }

    public async Task<Result<LoginResult>> ChangePasswordAsync(Guid userId, string currentPassword,
        string newPassword, string replacementRefreshHash)
        => await _db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _db.ChangeTracker.Clear();
            return await ChangePasswordCoreAsync(userId, currentPassword, newPassword, replacementRefreshHash);
        });

    private async Task<Result<LoginResult>> ChangePasswordCoreAsync(Guid userId, string currentPassword,
        string newPassword, string replacementRefreshHash)
    {
        if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 12 || newPassword.Length > 128 ||
            newPassword == currentPassword)
            return Result<LoginResult>.Fail("Mật khẩu mới cần từ 12 đến 128 ký tự và khác mật khẩu hiện tại.");

        await using var transaction = _db.Database.IsRelational()
            ? await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        if (_db.Database.IsRelational())
            await _db.Users.FromSqlInterpolated($"SELECT * FROM users WITH (UPDLOCK, HOLDLOCK) WHERE id = {userId}").LoadAsync();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
        if (user is null || !VerifyPassword(currentPassword, user.PasswordHash) ||
            !await _db.Tenants.AnyAsync(t => t.Id == user.TenantId && t.IsActive))
            return Result<LoginResult>.Fail("Mật khẩu hiện tại không đúng hoặc tài khoản không khả dụng.");

        user.SetPassword(HashPassword(newPassword));
        var tokens = await _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync();
        foreach (var token in tokens) token.Revoke();
        _db.RefreshTokens.Add(RefreshToken.Create(userId, replacementRefreshHash, DateTimeOffset.UtcNow.AddDays(30)));
        await _db.SaveChangesAsync();
        var role = await GetUserRoleAsync(userId);
        if (transaction is not null) await transaction.CommitAsync();
        return Result<LoginResult>.Ok(new(user.Id, user.TenantId, user.Email, user.DisplayName, role,
            user.MustChangePassword, user.SecurityStamp));
    }

    public async Task RevokeRefreshTokenAsync(string tokenHash, string? replacedByTokenHash = null)
    {
        var refreshToken = await _db.RefreshTokens
            .FirstOrDefaultAsync(rt => rt.TokenHash == tokenHash);

        if (refreshToken is not null)
        {
            refreshToken.Revoke(replacedByTokenHash);
            await _db.SaveChangesAsync();
        }
    }

    public async Task<User?> GetUserByIdAsync(Guid userId)
    {
        // Called by anonymous refresh endpoint — must find the user regardless of tenant.
        return await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId);
    }

    public async Task<string> GetUserRoleAsync(Guid userId)
    {
        // Called by anonymous refresh endpoint — must resolve role regardless of tenant.
        return await _db.UserRoles.IgnoreQueryFilters()
            .Where(ur => ur.UserId == userId)
            .Join(_db.Roles.IgnoreQueryFilters(), ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
            .FirstOrDefaultAsync() ?? "Sale";
    }

    public async Task<IReadOnlyList<UserListItem>> GetUsersByTenantAsync(Guid tenantId)
    {
        return await _db.Users
            .Where(u => u.TenantId == tenantId)
            .Select(u => new UserListItem(u.Id, u.DisplayName, u.Email, u.IsActive, u.CreatedAt))
            .ToListAsync();
    }

    public async Task<Result<UserListItem>> ToggleUserActiveAsync(Guid userId, Guid tenantId)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TenantId == tenantId);
        if (user is null)
            return Result<UserListItem>.Fail("Nguoi dung khong ton tai");

        if (user.IsActive)
            user.Deactivate();
        else
            user.Activate();

        await _db.SaveChangesAsync();
        return Result<UserListItem>.Ok(new UserListItem(user.Id, user.DisplayName, user.Email, user.IsActive, user.CreatedAt));
    }

    internal static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        var hash = pbkdf2.GetBytes(HashSize);
        return $"{HashPrefix}{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string password, string storedHash)
    {
        if (storedHash.StartsWith(HashPrefix, StringComparison.Ordinal))
            return VerifyPbkdf2(password, storedHash);

        // Legacy SHA256 (no prefix) — for migration only
        return VerifyLegacySha256(password, storedHash);
    }

    private static bool VerifyPbkdf2(string password, string storedHash)
    {
        var parts = storedHash[HashPrefix.Length..].Split('.');
        if (parts.Length != 2) return false;

        var salt = Convert.FromBase64String(parts[0]);
        var expectedHash = Convert.FromBase64String(parts[1]);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        var actualHash = pbkdf2.GetBytes(HashSize);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    private static bool VerifyLegacySha256(string password, string storedHash)
    {
        var hash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(hash),
            Encoding.UTF8.GetBytes(storedHash));
    }
}

public record LoginResult(Guid UserId, Guid TenantId, string Email, string DisplayName, string Role,
    bool MustChangePassword = false, string? SecurityStamp = null);
public record UserListItem(Guid Id, string DisplayName, string Email, bool IsActive, DateTimeOffset CreatedAt);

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
