using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;

namespace PharmaChat.Api.Endpoints;

public static class PaymentImageEndpoints
{
    public static IEndpointRouteBuilder MapPaymentImages(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/payment-images/{assetId:guid}", async (Guid assetId, Guid conversationId,
            ITenantAccessor tenant, AppDbContext db, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            if (tenant.TenantId == Guid.Empty) return Results.NotFound();
            var asset = await db.PaymentImageAssets.AsNoTracking().SingleOrDefaultAsync(a => a.Id == assetId &&
                a.TenantId == tenant.TenantId && a.ConversationId == conversationId &&
                db.Conversations.Any(c => c.Id == a.ConversationId && c.TenantId == tenant.TenantId), ct);
            return asset is null ? Results.NotFound() : Results.File(asset.Png, "image/png");
        }).RequireAuthorization("staff").WithTags("Payment images");
        return app;
    }
}
