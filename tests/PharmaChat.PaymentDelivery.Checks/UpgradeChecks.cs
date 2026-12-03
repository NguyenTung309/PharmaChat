using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static async Task UpgradeChecks()
    {
        var savedConnection = connection;
        var builder = new SqlConnectionStringBuilder(connection) { InitialCatalog = "pharmachat_t10b_upgrade_" + Guid.NewGuid().ToString("N") };
        connection = builder.ConnectionString;
        var script = Path.Combine(AppContext.BaseDirectory, "deploy", "migrations", "0022_payment_delivery.sql");
        var held = script + ".pending";
        var orders = Path.Combine(AppContext.BaseDirectory, "deploy", "migrations", "0023_orders_payment_reports.sql");
        try
        {
            // Only this executable's copied migration is withheld; repository migrations remain untouched.
            File.Move(script, held);
            File.Move(orders, orders + ".pending");
            await using var db = Db();
            await DatabaseMigrationRunner.MigrateAsync(db);
            db.Tenants.Add(PharmaChat.Domain.Tenants.Tenant.Create(Tenant, "upgrade", "Upgrade fixture"));
            await db.SaveChangesAsync();
            var conv = Conversation.Create(Tenant, "messenger", "upgrade-fixture"); db.Conversations.Add(conv);
            db.BankSettings.Add(new BankSettings { TenantId = Tenant, BankBin = "970000", BankName = "Fixture bank", AccountNumber = "00123456", AccountName = "FIXTURE", UpdatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
            db.ConversationCarts.Add(new ConversationCart { TenantId = Tenant, ConversationId = conv.Id, RecipientName = "Fixture recipient", Revision = 7 }); await db.SaveChangesAsync();
            var messageId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO messages(id,tenant_id,conversation_id,direction,sender_type,content) VALUES({messageId},{Tenant},{conv.Id},'in','contact','historic message')");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO sales_action_receipts(tenant_id,conversation_id,source_message_id,action_index,payload_hash,result_revision,outcome,effective_text,created_at) VALUES({Tenant},{conv.Id},{messageId},0,{'a'.ToString().PadLeft(64, 'a')},7,'validated','historic receipt',SYSDATETIMEOFFSET())");
            File.Move(held, script);
            await DatabaseMigrationRunner.MigrateAsync(db);
            File.Move(orders + ".pending", orders);
            await DatabaseMigrationRunner.MigrateAsync(db); await DatabaseMigrationRunner.MigrateAsync(db);
            db.ChangeTracker.Clear();
            Check((await db.BankSettings.SingleAsync()).AccountNumber == "00123456", "0021 -> 0022 preserves bank leading zeros");
            Check((await db.ConversationCarts.SingleAsync()).Revision == 7 && (await db.Messages.SingleAsync()).Content == "historic message", "Upgrade preserves cart and history");
            Check((await db.SalesActionReceipts.SingleAsync()).EffectiveText == "historic receipt", "Upgrade preserves receipt");
            Check(await db.BackgroundJobs.CountAsync() == 0 && await db.PaymentImageAssets.CountAsync() == 0, "Migration does not produce payment jobs/assets");
        }
        finally { if (File.Exists(held)) File.Move(held, script); if (File.Exists(orders + ".pending")) File.Move(orders + ".pending", orders); connection = savedConnection; }
    }
}
