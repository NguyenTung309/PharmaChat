using Microsoft.EntityFrameworkCore;
using PharmaChat.Domain.Tenants;

namespace PharmaChat.Api.Persistence;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(Guid tenantId, string email);
    Task<IReadOnlyList<User>> GetByTenantIdAsync(Guid tenantId);
}

public sealed class UserRepository : Repository<User>, IUserRepository
{
    public UserRepository(AppDbContext context) : base(context) { }

    public async Task<User?> GetByEmailAsync(Guid tenantId, string email)
    {
        return await _dbSet.FirstOrDefaultAsync(u => 
            u.TenantId == tenantId && u.Email == email && u.DeletedAt == null);
    }

    public async Task<IReadOnlyList<User>> GetByTenantIdAsync(Guid tenantId)
    {
        return await _dbSet.Where(u => u.TenantId == tenantId && u.DeletedAt == null)
            .ToListAsync();
    }
}
