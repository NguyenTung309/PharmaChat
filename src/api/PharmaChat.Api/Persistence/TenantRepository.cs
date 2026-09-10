using Microsoft.EntityFrameworkCore;
using PharmaChat.Domain.Tenants;

namespace PharmaChat.Api.Persistence;

public interface ITenantRepository : IRepository<Tenant>
{
    Task<Tenant?> GetBySlugAsync(string slug);
}

public sealed class TenantRepository : Repository<Tenant>, ITenantRepository
{
    public TenantRepository(AppDbContext context) : base(context) { }

    public async Task<Tenant?> GetBySlugAsync(string slug)
    {
        return await _dbSet.FirstOrDefaultAsync(t => t.Slug == slug && t.DeletedAt == null);
    }
}
