using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PharmaChat.Api.Endpoints;
using PharmaChat.Api.Hubs;
using PharmaChat.Api.Persistence;
using PharmaChat.Api.Services;
using PharmaChat.Api.Services.Jobs;
using PharmaChat.Domain.Conversations;
using PharmaChat.Domain.Orders;

internal static partial class OrdersChecks
{
    private static WebApplication Host()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Testing" });
        builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:5000");
        builder.Services.AddAuthentication("OrdersFixture").AddScheme<AuthenticationSchemeOptions, FixtureAuth>("OrdersFixture", _ => { });
        builder.Services.AddAuthorization(o => o.AddPolicy("staff", p => p.RequireAuthenticatedUser().RequireRole("Admin", "Sale").RequireAssertion(c => !c.User.HasClaim("password_change_required", "true"))));
        builder.Services.AddSignalR(); builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ITenantAccessor>(sp => { var t = new TenantAccessor(); var user = sp.GetRequiredService<IHttpContextAccessor>().HttpContext!.User;
            if (Guid.TryParse(user.FindFirstValue("tenant_id"), out var id)) t.Set(id); return t; });
        builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
        builder.Services.AddSingleton(TimeProvider.System); builder.Services.AddSingleton<JobWakeSignal>();
        builder.Services.AddScoped<SqlJobStore>(); builder.Services.AddScoped<DurableMessageService>(); builder.Services.AddScoped<NotificationService>(); builder.Services.AddScoped<ChatService>();
        var app = builder.Build(); app.UseAuthentication(); app.UseAuthorization(); app.MapOrders(); app.MapNotifications(); app.MapHub<ChatHub>("/hubs/chat");
        app.MapGet("/api/auth/me", (ClaimsPrincipal user) => Results.Ok(new { id = "21000000-0000-0000-0000-000000000001", email = "orders@example.invalid", displayName = "Nhân viên thử nghiệm", tenantId = user.FindFirstValue("tenant_id"), role = user.FindFirstValue(ClaimTypes.Role), mustChangePassword = false })).RequireAuthorization();
        app.MapPost("/api/auth/logout", () => Results.NoContent());
        app.MapGet("/api/chat/conversations", async (ChatService chat) => await chat.QueryConversationsAsync(null, null, null, 1, 25, Guid.Empty)).RequireAuthorization("staff");
        app.MapGet("/api/chat/conversations/{id:guid}", async (Guid id, ChatService chat) => await chat.GetConversationDetailAsync(id) is { } d ? Results.Ok(d) : Results.NotFound()).RequireAuthorization("staff");
        app.MapGet("/api/chat/pages", () => Results.Ok(Array.Empty<object>())).RequireAuthorization("staff");
        return app;
    }
    private static async Task Seed()
    {
        await using var db = Db();
        db.Tenants.AddRange(PharmaChat.Domain.Tenants.Tenant.Create(Tenant, "orders", "Orders fixture"), PharmaChat.Domain.Tenants.Tenant.Create(Foreign, "foreign", "Foreign fixture")); await db.SaveChangesAsync();
        var today = new DateTimeOffset(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date.AddHours(1), TimeSpan.FromHours(7));
        for (var i = 1; i <= 31; i++) await AddOrder(db, Tenant, "Khách " + i.ToString("D2"), i == 1 ? "0900123456" : "0987654321", today, i % 3 == 0, 320000, i is 1 or 3 ? 3 : 1);
        await AddOrder(db, Tenant, "Biên đầu", "0900000001", DateTimeOffset.Parse("2026-10-27T17:00:00Z"), false, 7, 1);
        await AddOrder(db, Tenant, "Biên cuối", "0900000002", DateTimeOffset.Parse("2026-10-28T17:00:00Z").AddTicks(-1), true, 11, 1);
        await AddOrder(db, Tenant, "Ngoài kỳ", "0900000003", DateTimeOffset.Parse("2026-10-28T17:00:00Z"), true, 13, 1);
        await AddOrder(db, Tenant, "Tiền lớn A", "0900000004", DateTimeOffset.Parse("2025-01-01T00:00:00Z"), true, long.MaxValue, 1);
        await AddOrder(db, Tenant, "Tiền lớn B", "0900000005", DateTimeOffset.Parse("2025-01-01T00:00:01Z"), true, long.MaxValue, 1);
        await AddOrder(db, Tenant, "Khách %_[~ đặc biệt", "0900000006", DateTimeOffset.Parse("2025-02-01T00:00:00Z"), false, 17, 1);
        await AddOrder(db, Tenant, "Tên bình thường", "0900000007", DateTimeOffset.Parse("2025-02-01T01:00:00Z"), false, 19, 1);
        await AddOrder(db, Foreign, "Bí mật tenant khác", "0900123456", DateTimeOffset.UtcNow, false, 999999, 1);
    }
    private static async Task AddOrder(AppDbContext db, Guid tenant, string name, string phone, DateTimeOffset at, bool paid, long total, int itemCount)
    {
        var conv = Conversation.Create(tenant, "messenger", Guid.NewGuid().ToString()); db.Conversations.Add(conv); await db.SaveChangesAsync();
        var source = Message.Create(conv.Id, tenant, "in", "contact", "đồng ý"); var instruction = Message.Create(conv.Id, tenant, "out", "agent", "Thông tin ngân hàng fixture"); db.Messages.AddRange(source, instruction); await db.SaveChangesAsync();
        var code = OrderCode.New(); var payment = new PaymentInstructionSnapshot(code, total.ToString(System.Globalization.CultureInfo.InvariantCulture), "970000", "Ngân hàng thử nghiệm", "00123456", "FIXTURE", code);
        var order = new Order { TenantId = tenant, ConversationId = conv.Id, SourceMessageId = source.Id, CheckoutCartRevision = 1, Code = code,
            CreatedAt = at, CreatedSequence = instruction.Sequence, InstructionMessageId = instruction.Id, TotalVnd = total, SubtotalVnd = total,
            SnapshotJson = JsonSerializer.Serialize(new OrderSnapshot(name, phone, "Địa chỉ riêng tư không trả trong list", "{}", payment, at)),
            PaymentStatus = paid ? "customer_reported_paid" : "awaiting_payment", ReportSourceMessageId = paid ? source.Id : null, ReportedAt = paid ? at.AddHours(1) : null, ReportedSequence = paid ? instruction.Sequence + 1 : null };
        db.Orders.Add(order);
        for (var i = 0; i < itemCount; i++) db.OrderItems.Add(new() { TenantId = tenant, OrderId = order.Id, SnapshotJson = JsonSerializer.Serialize(new ConversationCartItem { TenantId = tenant, ProductCode = "SKU" + i, NormalizedCode = "SKU" + i, Name = "Sản phẩm " + i, Unit = "hộp", Quantity = i + 1, PriceVnd = 100, StockQuantity = 100 }) });
        await db.SaveChangesAsync();
    }
    private sealed class FixtureAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var token = Request.Headers.Authorization.ToString().Replace("Bearer ", ""); if (token.Length == 0) token = Request.Query["access_token"].ToString();
            if (!new[] { "orders-admin", "orders-sale", "orders-foreign", "orders-empty", "orders-viewer", "orders-password-change" }.Contains(token)) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "21000000-0000-0000-0000-000000000001"), new(ClaimTypes.Role, token == "orders-sale" ? "Sale" : token == "orders-viewer" ? "Viewer" : "Admin") };
            if (token != "orders-empty") claims.Add(new("tenant_id", (token == "orders-foreign" ? Foreign : Tenant).ToString()));
            if (token == "orders-password-change") claims.Add(new("password_change_required", "true"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
        }
    }
}
