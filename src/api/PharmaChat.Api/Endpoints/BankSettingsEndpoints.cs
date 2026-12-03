using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data.Common;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Orders;

namespace PharmaChat.Api.Endpoints;

public static class BankSettingsEndpoints
{
    public static IEndpointRouteBuilder MapBankSettings(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/settings/bank").RequireAuthorization("staff").WithTags("Bank settings");
        group.MapGet("", async (ITenantAccessor tenant, AppDbContext db, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            if (tenant.TenantId == Guid.Empty) return Results.Forbid();
            try { return Results.Ok(Response(await db.BankSettings.AsNoTracking().SingleOrDefaultAsync(x => x.TenantId == tenant.TenantId, ct))); }
            catch (Exception ex) when (!ct.IsCancellationRequested && DatabaseFailure(ex)) { return Failure(false); }
        });
        group.MapPut("", async (UpdateBankSettingsRequest input, ITenantAccessor tenant, AppDbContext db, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            if (tenant.TenantId == Guid.Empty) return Results.Forbid();
            var bin = input.BankBin?.Trim(); var bank = input.BankName?.Trim();
            var account = input.AccountNumber?.Trim(); var name = input.AccountName?.Trim();
            var code = BankSettings.Validate(bin, bank, account, name);
            if (code is not null) return Results.BadRequest(new { error = "Thông tin ngân hàng không hợp lệ. Vui lòng kiểm tra trường được đánh dấu.", code });
            try
            {
                var result = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
                {
                    // A retried transaction must re-read SQL, including an ambiguously committed insert.
                    db.ChangeTracker.Clear();
                    await using var transaction = await db.Database.BeginTransactionAsync(ct);
                    // PK range lock also serializes two first-time inserts for the same tenant.
                    var row = await db.BankSettings.FromSqlInterpolated($"SELECT * FROM bank_settings WITH(UPDLOCK,HOLDLOCK) WHERE tenant_id={tenant.TenantId}")
                        .SingleOrDefaultAsync(ct);
                    if (row is null) { row = new BankSettings { TenantId = tenant.TenantId }; db.BankSettings.Add(row); }
                    if (row.BankBin != bin || row.BankName != bank || row.AccountNumber != account || row.AccountName != name)
                    {
                        row.BankBin = bin!; row.BankName = bank!; row.AccountNumber = account!; row.AccountName = name!;
                        row.UpdatedAt = DateTimeOffset.UtcNow;
                    }
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                    return Response(row);
                });
                return Results.Ok(result);
            }
            // Uncommitted attempts roll back on disposal; a lost commit acknowledgement stays ambiguous.
            catch (Exception ex) when (!ct.IsCancellationRequested && DatabaseFailure(ex)) { return Failure(true); }
        });
        return app;
    }
    private static BankSettingsResponse Response(BankSettings? row) => row is null ? new(false, null)
        : new(true, new(row.BankBin, row.BankName, row.AccountNumber, row.AccountName, row.UpdatedAt));
    private static bool DatabaseFailure(Exception error) => error is DbException or DbUpdateException or RetryLimitExceededException;
    private static IResult Failure(bool write) => Results.Json(new {
        error = write ? "Không thể lưu cấu hình ngân hàng. Vui lòng tải lại để kiểm tra trước khi thử lại." : "Không thể tải cấu hình ngân hàng. Vui lòng thử lại.",
        code = write ? "bank_save_failed" : "bank_read_failed"
    }, statusCode: 500);
}
