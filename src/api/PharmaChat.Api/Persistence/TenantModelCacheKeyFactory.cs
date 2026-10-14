using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace PharmaChat.Api.Persistence;

public sealed class TenantModelCacheKeyFactory : IModelCacheKeyFactory
{
    /// <summary>
    /// Keys the EF model cache by (context type, tenant id) so each tenant gets
    /// its own model.  Without this, the first DbContext instance's _tenantId
    /// would be baked into the single shared model, making every tenant's
    /// queries filter by tenant A's id.
    /// </summary>
    public object Create(DbContext context, bool designTime)
    {
        if (context is AppDbContext app)
            return (context.GetType(), app.ModelTenantId, designTime);

        return context.GetType();
    }
}
