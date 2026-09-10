using Microsoft.EntityFrameworkCore;
using PharmaChat.Domain.Conversations;

namespace PharmaChat.Api.Persistence;

public interface IConversationRepository : IRepository<Conversation>
{
    Task<Conversation?> GetByExternalThreadIdAsync(Guid tenantId, string platform, string externalThreadId);
    Task<IReadOnlyList<Conversation>> GetByTenantIdAsync(Guid tenantId);
}

public sealed class ConversationRepository : Repository<Conversation>, IConversationRepository
{
    public ConversationRepository(AppDbContext context) : base(context) { }

    public async Task<Conversation?> GetByExternalThreadIdAsync(Guid tenantId, string platform, string externalThreadId)
    {
        return await _dbSet.FirstOrDefaultAsync(c =>
            c.TenantId == tenantId &&
            c.Platform == platform &&
            c.ExternalThreadId == externalThreadId &&
            c.DeletedAt == null);
    }

    public async Task<IReadOnlyList<Conversation>> GetByTenantIdAsync(Guid tenantId)
    {
        return await _dbSet.Where(c => c.TenantId == tenantId && c.DeletedAt == null)
            .OrderByDescending(c => c.LastMessageAt)
            .ToListAsync();
    }
}
