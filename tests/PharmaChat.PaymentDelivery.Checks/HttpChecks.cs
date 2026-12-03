using System.Net;
using System.Net.Http.Headers;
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
using PharmaChat.Domain.Orders;

internal static partial class PaymentChecks
{
    private static readonly PaymentInstructionSnapshot Snapshot = new("PC01ARZ3NDEKTSV4RRFFQ69G5FAV", "320000", "970000", "Ngân hàng thử nghiệm",
        "00123456", "TAI KHOAN THU NGHIEM", "PC01ARZ3NDEKTSV4RRFFQ69G5FAV");
    private static async Task HttpChecks(bool serve)
    {
        await using var db = Db();
        await db.Database.ExecuteSqlRawAsync("UPDATE background_jobs SET status='succeeded',lease_until=NULL,lease_owner=NULL");
        var pair = await PaymentFixture(db, "Khách thử nghiệm A", "failed");
        var other = await PaymentFixture(db, "Khách thử nghiệm B", "delivery_unknown");

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Testing" });
        builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:5000");
        builder.Services.AddAuthentication("Fixture").AddScheme<AuthenticationSchemeOptions, FixtureAuth>("Fixture", _ => { });
        builder.Services.AddAuthorization(o => o.AddPolicy("staff", p => p.RequireAuthenticatedUser().RequireRole("Admin", "Sale")
            .RequireAssertion(c => !c.User.HasClaim("password_change_required", "true"))));
        builder.Services.AddSignalR(); builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ITenantAccessor>(sp =>
        {
            var accessor = new TenantAccessor(); var user = sp.GetRequiredService<IHttpContextAccessor>().HttpContext!.User;
            if (Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenant)) accessor.Set(tenant);
            return accessor;
        });
        builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlServer(connection, sql => sql.EnableRetryOnFailure()));
        builder.Services.AddScoped<ChatService>();
        builder.Services.AddSingleton(TimeProvider.System); builder.Services.AddSingleton<JobWakeSignal>();
        builder.Services.AddScoped<SqlJobStore>(); builder.Services.AddScoped<DurableMessageService>(); builder.Services.AddScoped<ConversationModeService>(); builder.Services.AddScoped<NotificationService>();
        builder.Services.AddHostedService<ChatEventWorker>();
        var app = builder.Build(); app.UseAuthentication(); app.UseAuthorization(); app.MapPaymentImages(); app.MapBankSettings(); app.MapOrders(); app.MapNotifications(); app.MapHub<ChatHub>("/hubs/chat");
        app.MapGet("/api/auth/me", (ClaimsPrincipal user) => Results.Ok(new { id = "20000000-0000-0000-0000-000000000001", email = "fixture@example.invalid",
            tenantId = user.FindFirstValue("tenant_id"), role = user.FindFirstValue(ClaimTypes.Role), mustChangePassword = false })).RequireAuthorization();
        app.MapGet("/api/chat/conversations", async (ChatService chat) => await chat.QueryConversationsAsync(null, null, null, 1, 25, Guid.Empty)).RequireAuthorization("staff");
        app.MapGet("/api/chat/conversations/{id:guid}", async (Guid id, ChatService chat) =>
            await chat.GetConversationDetailAsync(id) is { } detail ? Results.Ok(detail) : Results.NotFound()).RequireAuthorization("staff");
        app.MapGet("/api/chat/pages", () => Results.Ok(Array.Empty<object>())).RequireAuthorization("staff");
        app.MapPost("/api/auth/logout", () => Results.NoContent());
        app.MapPost("/api/chat/conversations/{id:guid}/takeover", async (Guid id, ChangeModeRequest request, ConversationModeService modes) => {
            try { var conv = await modes.ChangeModeAsync(id, "human", request.ExpectedRevision, Guid.Parse("20000000-0000-0000-0000-000000000001")); return conv is null ? Results.NotFound() : Results.Ok(new ConversationModeResponse(conv.ReplyMode, conv.ModeRevision, conv.ModeChangedAt, conv.ModeChangedBy)); }
            catch (ConversationModeConflictException) { return Results.Conflict(); }
        }).RequireAuthorization("staff");
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:5000") };
            var path = $"/api/payment-images/{pair.ImageMessage.PaymentImageId}?conversationId={pair.Conversation.Id}";
            Check((await client.GetAsync(path)).StatusCode == HttpStatusCode.Unauthorized, "Anonymous image denied");
            foreach (var token in new[] { "foreign", "empty", "viewer", "password-change" })
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "fixture-" + token);
                var denied = await client.GetAsync(path);
                Check(denied.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, token + " image denied");
            }
            foreach (var role in new[] { "admin", "sale" })
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "fixture-" + role);
                var response = await client.GetAsync(path);
                Check(response.StatusCode == HttpStatusCode.OK && (await response.Content.ReadAsByteArrayAsync()).SequenceEqual(Png()), role + " gets exact PNG");
                Check(response.Headers.CacheControl?.NoStore == true && response.Headers.GetValues("X-Content-Type-Options").Single() == "nosniff", "Private PNG cache/headers");
                Check(response.Content.Headers.ContentType?.MediaType == "image/png", "PNG MIME");
            }
            Check((await client.GetAsync($"/api/payment-images/{pair.ImageMessage.PaymentImageId}?conversationId={other.Conversation.Id}")).StatusCode == HttpStatusCode.NotFound,
                "Same tenant foreign conversation denied");
            var detail = await client.GetStringAsync("/api/chat/conversations/" + pair.Conversation.Id);
            Check(detail.Contains("\"image/png\"") && !detail.Contains("metadataJson") && !detail.Contains("data:image"), "Typed detail without raw metadata/blob");
            await OrderHttpChecks(client);
            db.ChangeTracker.Clear();
            var saleOrder = await db.Orders.AsNoTracking().FirstAsync(o => o.PaymentStatus == "awaiting_payment" && o.Id != browserOrderId);
            var saleSource = await Evidence(saleOrder.ConversationId, "Tôi đã thanh toán đơn " + saleOrder.Code);
            var info = new { conversationId = pair.Conversation.Id, otherConversationId = other.Conversation.Id,
                assetId = pair.ImageMessage.PaymentImageId, orderId = browserOrderId, reportSourceId = browserReportSourceId,
                saleOrderId = saleOrder.Id, saleSourceId = saleSource.Id, baseUrl = "http://localhost:3000", fixture = "Synthetic PNG, NOT a VietQR" };
            var directory = Environment.GetEnvironmentVariable("PHARMACHAT_T10B_ARTIFACTS");
            if (directory is not null) await File.WriteAllTextAsync(Path.Combine(directory, "browser-fixture.json"), JsonSerializer.Serialize(info));
            if (serve) { Console.WriteLine($"Fixture ready; SQL-backed API, synthetic PNG, no live providers. Checks so far: {passed}"); await app.WaitForShutdownAsync(); }
        }
        finally { await app.StopAsync(); await app.DisposeAsync(); }
    }

    private static async Task<(PharmaChat.Domain.Conversations.Conversation Conversation, PharmaChat.Domain.Conversations.Message TextMessage,
        PharmaChat.Domain.Conversations.Message ImageMessage)> PaymentFixture(AppDbContext db, string name, string imageStatus)
    {
        return await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var contact = PharmaChat.Domain.Contacts.Contact.Create(Tenant, name); db.Contacts.Add(contact); await db.SaveChangesAsync();
            var conv = PharmaChat.Domain.Conversations.Conversation.Create(Tenant, "messenger", Guid.NewGuid().ToString(), contact.Id);
            conv.SetMessengerIdentity("fixture-page", "fixture-recipient-" + conv.Id); db.Conversations.Add(conv); await db.SaveChangesAsync();
            var staged = await new PaymentInstructionDelivery(db, new SqlJobStore(db, TimeProvider.System)).StageAsync(conv, Snapshot, Png());
            staged.Text.SetDelivery("sent", "fixture-text-mid"); staged.TextJob.Status = "succeeded";
            staged.Image.SetDelivery(imageStatus); staged.ImageJob.Status = imageStatus;
            await db.SaveChangesAsync(); await tx.CommitAsync(); return (conv, staged.Text, staged.Image);
        });
    }

    private sealed class FixtureAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var token = Request.Headers.Authorization.ToString().Replace("Bearer ", "");
            if (string.IsNullOrEmpty(token)) token = Request.Query["access_token"].ToString();
            if (!new[] { "fixture-admin", "fixture-sale", "fixture-foreign", "fixture-empty", "fixture-viewer", "fixture-password-change" }.Contains(token))
                return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "20000000-0000-0000-0000-000000000001"),
                new(ClaimTypes.Role, token == "fixture-sale" ? "Sale" : token == "fixture-viewer" ? "Viewer" : "Admin") };
            if (token != "fixture-empty") claims.Add(new("tenant_id", token == "fixture-foreign" ? Guid.NewGuid().ToString() : Tenant.ToString()));
            if (token == "fixture-password-change") claims.Add(new("password_change_required", "true"));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
        }
    }
}
