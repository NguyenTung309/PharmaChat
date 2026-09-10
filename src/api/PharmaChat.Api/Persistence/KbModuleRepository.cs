using Microsoft.EntityFrameworkCore;
using PharmaChat.Domain.KnowledgeBase;

namespace PharmaChat.Api.Persistence;

public interface IKbModuleRepository : IRepository<KbModule>
{
    Task<KbModule?> GetByCodeAsync(string code);
    Task<IReadOnlyList<KbModule>> GetAllActiveAsync();
}

public sealed class KbModuleRepository : Repository<KbModule>, IKbModuleRepository
{
    public KbModuleRepository(AppDbContext context) : base(context) { }

    public async Task<KbModule?> GetByCodeAsync(string code)
    {
        return await _dbSet.FirstOrDefaultAsync(m =>
            m.Code == code && m.DeletedAt == null);
    }

    public async Task<IReadOnlyList<KbModule>> GetAllActiveAsync()
    {
        return await _dbSet.Where(m => m.DeletedAt == null)
            .ToListAsync();
    }
}
