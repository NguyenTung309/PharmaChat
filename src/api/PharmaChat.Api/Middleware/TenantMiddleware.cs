using System.Security.Claims;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Middleware;

public sealed class TenantMiddleware
{
    private readonly RequestDelegate _next;

    public TenantMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, TenantAccessor tenantAccessor)
    {
        // Set tenant from JWT if available
        var tenantIdClaim = context.User?.FindFirst("tenant_id")?.Value;
        if (Guid.TryParse(tenantIdClaim, out var tenantId))
        {
            tenantAccessor.Set(tenantId);
        }

        await _next(context);
    }
}